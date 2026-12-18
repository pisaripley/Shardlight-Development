using UnityEngine;
using System.Collections;
using System.Collections.Generic;

// Forest-only encounter. All positions use the existing flat terrain's world coordinates.
public sealed class ForestChimes : MonoBehaviour
{
    const string Flag = "wilds:tree";
    public static bool Solved => Story.Has(Flag) || ShardlightHUD.HasShard("Sight");
    static Vector3 P(float x,float z,float y=0) => new Vector3(x,y,z);
    static readonly Vector3 up = Vector3.up, right = Vector3.right, north = Vector3.forward;
    readonly Vector3[] sites = { P(-16,16), P(-26,20), P(-13,28), P(-5,20), P(2.7f,16), P(-5,29) };
    readonly string[] clues = {
        "Align all five arrows. Each turn rotates the cube and its immediate neighbors 90°.",
        "Sealed Cage • Three seals bind the cage.",
        "Hollow Village • Catch 3 fireflies and return them to Pip by the huts.",
        "Forgotten Ruins • Two stones are missing from the altar.",
        "Skywalk • Light the three scattered lanterns in order of their markings.",
        "Ancient Tree • Place the five crystals in the hollow sockets."
    };
    readonly bool[] earned = new bool[5], placed = new bool[5];
    readonly bool[] collected = new bool[5];
    // Quarter turns clockwise as viewed from the trail. Any common direction wins.
    readonly int[] turns = { 3, 0, 2, 1, 0 };
    readonly Renderer[] dials = new Renderer[5];
    bool rotating;
    readonly Vector3[] lanterns = { P(-22,12), P(2.7f,19.5f,1.65f)+right*.82f, P(-22,29) };
    readonly Vector3 entry = P(-11.6f,7.1f);
    bool greeted, introduced;
    readonly GameObject[] stones = new GameObject[2];
    readonly Vector3[] homes = new Vector3[2];
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly List<Material> surfaces = new List<Material>();
    readonly Dictionary<Material,List<CombineInstance>> scenery = new Dictionary<Material,List<CombineInstance>>();
    readonly List<Transform> motes = new List<Transform>();
    readonly List<Vector3> origins = new List<Vector3>();
    readonly Transform[] doors = new Transform[2];
    readonly GameObject[] bars = new GameObject[7];
    readonly Renderer[] trails = new Renderer[5];
    readonly Vector3[] switches = { P(-28,10),P(-7,25),P(-11,14) };
    readonly Vector3[] bugs = { P(-24,16),P(0,18),P(-8,31) };
    readonly bool[] caught = new bool[3], opened = new bool[3];
    int count, sockets, stage, held=-1, seated, nearby=-1;

    float lastHint;
    ShardPickup reward;
    Material wood, bark, stone, leaf, jade, gold, violet, night;
    Mesh crystal, cube, ball, log;
    AudioClip wind;

    public static void Lock(ShardPickup shard)
    {
        var f=new GameObject("Whispering Wilds").AddComponent<ForestChimes>();
        f.reward=shard;
        shard.PlaceInForest(f.sites[5]+up*1.1f);
        shard.gameObject.SetActive(Solved && !ShardlightHUD.HasShard("Sight"));
        f.Build();
    }

    Material Surface(Color color, float glow)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
        material.SetFloat("_Smoothness", .8f);
        if (glow > 0)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * glow);
        }
        surfaces.Add(material); return material;
    }

    static Mesh CutCrystal()
    {
        var vertices = new Vector3[36];
        var triangles = new int[36];
        for (int i = 0; i < 6; i++)
        {
            Vector3 a = Quaternion.Euler(0, i * 60, 0) * Vector3.right * .21f;
            Vector3 b = Quaternion.Euler(0, (i + 1) * 60, 0) * Vector3.right * .21f;
            int j = i * 6;
            vertices[j] = Vector3.up * .42f;
            vertices[j+1] = vertices[j+5] = a;
            vertices[j+2] = vertices[j+4] = b;
            vertices[j+3] = Vector3.down * .28f;
        }
        for (int j = 0; j < triangles.Length; j++) triangles[j] = j;
        var mesh = new Mesh { name = "Forest chime", vertices = vertices, triangles = triangles };
        mesh.RecalculateNormals();
        return mesh;
    }


    static Mesh Shape(PrimitiveType kind)
    {
        var temp=GameObject.CreatePrimitive(kind);
        temp.SetActive(false);
        var mesh=temp.GetComponent<MeshFilter>().sharedMesh;
        Destroy(temp);
        return mesh;
    }

    // Merge the static decorations by material to keep draw calls low on Quest.
    void Decor(Mesh mesh,Vector3 p,Vector3 scale,Material mat,Quaternion rot=default)
    {
        if(!scenery.TryGetValue(mat,out var list)) scenery[mat]=list=new List<CombineInstance>();
        list.Add(new CombineInstance{mesh=mesh,transform=Matrix4x4.TRS(p,rot==default?Quaternion.identity:rot,scale)});
    }

    void Branch(Vector3 a,Vector3 b,float width,Material mat)
    {
        Decor(log,(a+b)/2,new Vector3(width,(b-a).magnitude/2,width),mat,Quaternion.FromToRotation(up,b-a));
    }

    Renderer Model(string label,Mesh mesh,Vector3 p,Vector3 scale,Material mat,Transform parent=null)
    {
        var g=new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer));
        g.transform.SetParent(parent?parent:transform,false);
        g.transform.localPosition=p;
        g.transform.localScale=scale;
        g.GetComponent<MeshFilter>().sharedMesh=mesh;
        var r=g.GetComponent<Renderer>();
        r.sharedMaterial=mat;
        r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        return r;
    }

    Renderer Target(string label,Vector3 p,Mesh mesh,Vector3 size,Material mat,System.Action<Renderer> act)
    {
        var r=Model(label,mesh,p,size,mat);
        var box=r.gameObject.AddComponent<BoxCollider>();
        box.isTrigger=true;
        box.size=new Vector3(.6f/size.x,.66f/size.y,.6f/size.z);
        r.gameObject.AddComponent<ForestNote>().Bind(label,()=>act(r));
        return r;
    }

    void Glow(Renderer r)
    {
        r.sharedMaterial=jade;
        r.GetComponent<BoxCollider>().enabled=false;
    }

    void Build()
    {
        cube=Shape(PrimitiveType.Cube); ball=Shape(PrimitiveType.Sphere); log=Shape(PrimitiveType.Cylinder);
        crystal=CutCrystal(); meshes.Add(crystal);
        wood=Surface(new Color(.39f,.18f,.14f),0);
        bark=Surface(new Color(.18f,.09f,.21f),0);
        stone=Surface(new Color(.33f,.34f,.49f),0);
        leaf=Surface(new Color(.06f,.36f,.36f),.12f);
        jade=Surface(new Color(.07f,1,.81f),1.5f);
        gold=Surface(new Color(1,.56f,.09f),1.4f);
        violet=Surface(new Color(.65f,.22f,1),.8f);
        night=Surface(new Color(.09f,.04f,.17f),.2f);
        for(int i=0;i<5;i++){
            collected[i]=Solved||Story.Has("wilds:earned"+i);
            earned[i]=collected[i]||Story.Has("wilds:drop"+i);
            placed[i]=Solved||Story.Has("wilds:placed"+i);
            if(collected[i]) count++;
            if(placed[i]) sockets++;
        }
        Keeper(); Grove(); Cage(); Village(); Ruins(); Walk(); Tree(); Woods();
        for(int i=0;i<5;i++) if(earned[i]&&!collected[i])Drop(i,false);
        foreach(var pair in scenery){
            var m=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
            m.CombineMeshes(pair.Value.ToArray());
            meshes.Add(m);
            Model("Wilds scenery",m,Vector3.zero,Vector3.one,pair.Key);
        }
        scenery.Clear();
    }

    void Say(string line){ ShardlightHUD.ShowHint(line,6f); lastHint=Time.time; }
    void Keeper()
    {
        var body=Model("Rowan",ball,entry+up*1.05f,Vector3.one,bark);
        var head=Model("Hood",ball,up*.45f,new Vector3(.8f,.82f,.8f),leaf,body.transform);
        Eyes(head.transform);
        Model("Cloak",ball,-up*.31f,new Vector3(.84f,1.32f,.77f),leaf,body.transform);
        Model("Clasp",crystal,P(0,-.5f,.02f),Vector3.one*.4f,gold,body.transform);
        for(int d=-1;d<=1;d+=2)
            Model("Leaf",ball,P(.33f*d,0,.81f),new Vector3(.17f,.52f,.2f),jade,body.transform).transform.localRotation=Quaternion.Euler(0,0,-38*d);
        var box=body.gameObject.AddComponent<BoxCollider>();
        box.isTrigger=true; box.size=new Vector3(1,2,.9f);
        var npc=body.gameObject.AddComponent<NPCDialogue>();
        npc.npcName="Rowan";npc.facePlayer=false;
        npc.onFinished=new UnityEngine.Events.UnityEvent();
        npc.onFinished.AddListener(()=>introduced=true);
        npc.lines=new[]{
            new NPCDialogue.Line{text="The Ancient Tree holds the Shard of Sight. Find five crystals to open it. Each trial drops one on the ground. Pick it up and set it in any empty socket at the tree."},
            new NPCDialogue.Line{text="Make five arrows agree. Break the three seals on the cage. Return two marked stones to their altar."},
            new NPCDialogue.Line{text="Pip lost three fireflies. Bring them back alive. The three lanterns are a different trial. Count their marks to learn the order."}
        };
    }

    void Earn(int i)
    {
        if(earned[i])return;
        earned[i]=true;
        Story.Set("wilds:drop"+i);
        Drop(i,true);
        ShardlightHUD.PlayChime(2);
        Say("Trial complete! Look down and pick up the glowing crystal.");
        nearby=-1;
    }

    void Drop(int i,bool fresh)
    {
        // Re-entering the forest restores unclaimed crystals by their trial.
        Vector3 floor=sites[i]-north;
        var cam=Camera.main;
        if(fresh && cam){
            var face=Vector3.ProjectOnPlane(cam.transform.forward,up).normalized;
            var ahead=cam.transform.position+face*1.08f;
            if(Physics.Raycast(ahead,Vector3.down,out var hit,5,~0,QueryTriggerInteraction.Ignore)
                && hit.normal.y>.72f)floor=hit.point;
        }
        var gem=Target("Pick up forest crystal",floor+up*.38f,crystal,Vector3.one*1.16f,jade,r=>{
            if(collected[i])return;
            collected[i]=true;Story.Set("wilds:earned"+i);
            r.gameObject.SetActive(false);
            count++;
            ShardlightHUD.PlayChime(2);
            Say(count+" / 5 crystals collected. "+(count==5?clues[5]:"Place it at the tree now or keep exploring."));
        });
        gem.GetComponent<BoxCollider>().size=new Vector3(.76f,.84f,.76f);
        Model("Gold halo",log,-up*.28f,new Vector3(.63f,.018f,.63f),gold,gem.transform);
        if(fresh)StartCoroutine(Land(gem.transform));
    }

    IEnumerator Land(Transform gem)
    {
        var end=gem.position;
        for(float t=0;t<1;t+=Time.deltaTime*2.5f){
            gem.position=end+up*(1-t*t)*.65f;
            yield return null;
        }
        gem.position=end;
    }

    void Grove()
    {
        var p=sites[0];
        Decor(cube,p+up*.62f,new Vector3(3.7f,.16f,.78f),wood);
        for(int side=-1;side<=1;side+=2)
            Branch(p+right*side*1.47f,p+right*side*1.47f+up*.6f,.38f,stone);
        for(int i=0;i<5;i++){
            int k=i;
            if(earned[0])turns[i]=0;
            var center=p+right*(i-2)*.73f+up*1.2f;
            var dial=Target("Turn cube "+(i+1),center,cube,Vector3.one*.5f,night,r=>{
                if(!rotating&&!earned[0])StartCoroutine(Turn(k));
            });
            dials[i]=dial;
            dial.GetComponent<BoxCollider>().size=Vector3.one*1.28f;
            foreach(int face in new[]{-1,1}){
                float z=face*.52f;
                Model("Shaft",cube,P(0,z,-.04f),new Vector3(.12f,.68f,.05f),gold,dial.transform);
                for(int side=-1;side<=1;side+=2)
                    Model("Arrowhead",cube,P(.136f*side,z,.226f),new Vector3(.13f,.46f,.05f),gold,dial.transform)
                        .transform.localRotation=Quaternion.Euler(0,0,45*side);
            }
            dial.transform.localRotation=Quaternion.Euler(0,0,-90*turns[i]);
            if(earned[0])Glow(dial);
        }
    }

    IEnumerator Turn(int index)
    {
        rotating=true;
        int left=Mathf.Max(0,index-1), rightmost=Mathf.Min(4,index+1);
        for(float t=0;t<1;t+=Time.deltaTime*6){
            for(int i=left;i<=rightmost;i++)
                dials[i].transform.localRotation=Quaternion.Euler(0,0,-90*(turns[i]+Mathf.SmoothStep(0,1,t)));
            yield return null;
        }
        for(int i=left;i<=rightmost;i++){
            turns[i]=(turns[i]+1)%4;
            dials[i].transform.localRotation=Quaternion.Euler(0,0,-90*turns[i]);
        }
        rotating=false;
        if(!System.Array.TrueForAll(turns,t=>t==turns[0]))yield break;
        foreach(var dial in dials)Glow(dial);
        Earn(0);
    }

    void Cage()
    {
        var p=sites[1];
        // A shallow rock shelter frames the cage, open on the trail side.
        for(int j=-1;j<=1;j++){
            Decor(ball,p+P(1.85f*j,1.65f,1),new Vector3(2.5f,4.6f,1.6f),stone);
            Decor(ball,p+P(1.55f*j,.7f,3.1f),new Vector3(3.4f,1.8f,3.6f),bark);
            Decor(crystal,p+P(1.2f*j,-.64f,2.72f),Vector3.one*.61f,violet);
        }
        Decor(log,p+up*.15f,new Vector3(2,.15f,2),stone);
        if(earned[1])return;
        for(int i=0;i<bars.Length;i++){
            var v=Quaternion.Euler(0,360f*i/bars.Length,0)*north;
            bars[i]=Model("Thorns",log,p+v*.83f+up*1.2f,new Vector3(.12f,1.2f,.12f),bark).gameObject;
        }
        var prize=Target("Take the caged crystal",p+up*1.24f,crystal,Vector3.one,violet,r=>{
            if(System.Array.IndexOf(opened,false)>=0){Say(clues[1]);return;}
            r.gameObject.SetActive(false); Earn(1);
        });
        for(int i=0;i<3;i++){
            int k=i;
            Branch(switches[i],switches[i]+up*1.55f,.55f,bark);
            Target("Break a seal",switches[i]+up*1.15f-north*.34f,ball,Vector3.one*.43f,gold,r=>{
                opened[k]=true; Glow(r);
                if(System.Array.IndexOf(opened,false)<0){
                    foreach(var b in bars)b.SetActive(false);
                    prize.sharedMaterial=jade; Say("The cage opens. Take its crystal.");
                }else Say(System.Array.FindAll(opened,b=>b).Length+" / 3 seals broken.");
            });
        }
    }

    void Village()
    {
        var p=sites[2];
        for(int j=-1;j<=1;j++){
            var h=p+right*j*2.6f+north*1.8f+up*(2.6f+j*.65f);
            Branch(h-up*4,h+up*3,.65f,bark);
            Decor(log,h,new Vector3(2.5f,.12f,2.5f),wood);
            Decor(log,h+up*.83f,new Vector3(1.9f,.8f,1.9f),bark);
            Decor(ball,h+up*1.6f,new Vector3(2.6f,1,2.6f),leaf);
            for(int k=-1;k<=1;k++)Decor(ball,h+up*.85f+Quaternion.Euler(0,k*54,0)*(-north*.96f),new Vector3(.29f,.52f,.16f),gold);
        }
        var friend=Target("Speak to Pip",p+up*1.35f,ball,new Vector3(.72f,.86f,.72f),jade,r=>{
            if(earned[2]){Say("Pip • The tree remembers every light.");return;}
            if(System.Array.IndexOf(caught,false)<0)Earn(2);
            else Say("Pip • My three fireflies scattered. Look for gold bodies and fluttering wings.");
        });
        Eyes(friend.transform);
        if(earned[2])return;
        for(int i=0;i<3;i++){
            int k=i;
            var fly=Target("Catch firefly",bugs[i]+up*1.32f,ball,Vector3.one*.34f,gold,r=>{
                caught[k]=true;r.gameObject.SetActive(false);
                int n=System.Array.FindAll(caught,b=>b).Length;
                Say(n==3?"All three safe! Return to Pip.":n+" / 3 fireflies for Pip at the huts. Lanterns light by hand.");
            });
            foreach(int side in new[]{-1,1})
                Model("Wing",ball,P(.83f*side,0,.46f),new Vector3(1.1f,.36f,.6f),jade,fly.transform).transform.localRotation=Quaternion.Euler(0,0,side*35);
            Float(fly.transform);
        }
    }

    void Ruins()
    {
        var p=sites[3];
        for(int i=0;i<2;i++){
            int k=i, side=i*2-1;
            var a=p+right*side*1.65f;
            Branch(a,a+up*3.6f,.56f,stone);
            homes[i]=i==0?P(-20,23,1.05f):P(5,31,1.05f);
            Branch(homes[i]-up*1.1f,homes[i]-up*.3f,.55f,bark);
            var plate=p-right*side*.8f+north*1.75f+up*.52f;
            Branch(plate-up*.55f,plate,.61f,stone);
            Material tint=i==0?gold:violet;
            var slab=Target("Set down "+(i+1)+"-mark stone",plate,log,new Vector3(.94f,.09f,.94f),tint,r=>{
                if(held!=k){
                    Say(held>=0?"The markings disagree.":"An empty stone setting.");
                    return;
                }
                stones[k].transform.position=plate+up*.42f;
                held=-1;Glow(r);
                if(++seated==2)Earn(3);else Say("One stone remains.");
            });
            var rock=Target("Lift "+(i+1)+"-mark stone",homes[i],ball,Vector3.one*.67f,stone,r=>{
                if(held>=0){Say("Place the stone you are carrying first.");return;}
                held=k;r.GetComponent<BoxCollider>().enabled=false;
                Say("Carrying the "+(k+1)+"-mark stone.");
            });
            stones[i]=rock.gameObject;
            Model("Rune band",log,Vector3.zero,new Vector3(1.04f,.056f,1.04f),tint,rock.transform);
            for(int j=0;j<=i;j++){
                Model("Mark",crystal,P((j-i*.5f)*.32f,-.5f),Vector3.one*.42f,tint,rock.transform);
                Decor(crystal,plate+P((j-i*.5f)*.29f,-.48f),Vector3.one*.36f,jade);
            }
            if(earned[3]){Glow(slab);rock.GetComponent<BoxCollider>().enabled=false;rock.transform.position=plate+up*.42f;}
        }
        Branch(p+P(-2,0,3.6f),p+P(2,0,3.6f),.49f,stone);
    }

    void Walk()
    {
        var p=sites[4];
        for(int i=0;i<3;i++){
            int k=i;
            var a=p+north*(3.5f*i)+up*(i==0?0:1.65f);
            var b=p+north*(3.5f*(i+1))+up*(i==2?0:1.65f);
            var rot=Quaternion.LookRotation(b-a);
            var floor=new GameObject("Skywalk ramp").AddComponent<BoxCollider>();
            floor.transform.SetParent(transform);
            floor.transform.SetPositionAndRotation((a+b)/2-rot*up*.1f,rot);
            floor.size=new Vector3(2,.2f,(b-a).magnitude+.06f);
            for(int j=0;j<10;j++)
                Decor(cube,Vector3.Lerp(a,b,(j+.5f)/10)-rot*up*.08f,new Vector3(2,.15f,(b-a).magnitude*.097f),j%2==0?wood:bark,rot);
            for(int s=-1;s<=1;s+=2){
                var offset=right*s*.96f;
                Branch(a+offset,a+offset+up,.12f,wood);
                Branch(a+offset+up,b+offset+up,.055f,wood);
            }
            if(i!=1)Branch(lanterns[i],lanterns[i]+up*1.1f,.22f,wood);
            var lamp=Target("Light sky lantern",lanterns[i]+up*1.4f,log,new Vector3(.48f,.32f,.48f),violet,r=>{
                if(k!=stage){Say("The flame fades. Count the marks on the lanterns.");return;}
                Glow(r);trails[k].sharedMaterial=jade;
                stage++;
                if(stage==3)Earn(4);
                else Say(stage+" / 3 lanterns lit.");
            });

            lamp.GetComponent<BoxCollider>().size=new Vector3(1.52f,2.45f,1.52f);
            foreach(int sign in new[]{-1,1})
                Decor(log,lamp.transform.position+up*sign*.33f,new Vector3(.64f,.055f,.64f),wood);
            for(int j=0;j<=i;j++)
                Model("Lantern number",ball,P((j-i*.5f)*.28125f,-.52f),new Vector3(.1875f,.28125f,.1875f),night,lamp.transform);
            trails[i]=Model("Path of light",cube,(a+b)/2+up*.014f,new Vector3(.11f,.024f,(b-a).magnitude),night);
            trails[i].transform.rotation=rot;
            if(earned[4]){Glow(lamp);trails[i].sharedMaterial=jade;}
        }
    }

    void Tree()
    {
        var p=sites[5];
        for(int i=0;i<2;i++){
            float s=i*2-1;
            doors[i]=Model("Heartwood",log,p+right*s*.54f+up*1.6f,new Vector3(1.24f,1.64f,1.32f),wood).transform;
            var basePoint=p+right*s*1.62f;
            Branch(basePoint,basePoint+up*3,1.15f,bark);
            Branch(basePoint+up*3,p+up*5,1.55f,bark);
            for(int j=0;j<4;j++){
                var tip=basePoint+P(s*(1+j*.6f),j-2);
                Branch(basePoint+up*(1+j*.18f),tip,.54f,wood);
                Branch(tip,tip+P(s,0,-.26f),.31f,bark);
            }
        }
        for(int i=0;i<5;i++){
            int k=i;
            var foot=p+P((i-2)*1.08f,-2.65f+.31f*(i-2)*(i-2));
            Branch(foot,foot+up*.77f,.56f,stone);
            var socket=Target("Place a crystal",foot+up*1.15f,crystal,Vector3.one,night,r=>{
                if(count<=sockets){Say("No loose crystals. "+sockets+" / 5 placed.");return;}
                Story.Set("wilds:placed"+k); Glow(r);
                if(++sockets==5){
                    Story.Set(Flag);StartCoroutine(Reveal());
                }else Say(sockets+" / 5 crystals placed.");
            });
            if(placed[i])Glow(socket);
            trailsForTree[i]=Model("Root",log,(foot+p)/2+up*.07f,new Vector3(.095f,(foot-p).magnitude/2,.095f),Solved?jade:violet);
            trailsForTree[i].transform.rotation=Quaternion.FromToRotation(up,p-foot);
        }
        if(Solved)Open(1);
    }

    readonly Renderer[] trailsForTree=new Renderer[5];
    void Open(float t)
    {
        for(int i=0;i<2;i++)doors[i].position=sites[5]+up*1.6f+right*(i*2-1)*(.54f+t*1.1f);
    }
    IEnumerator Reveal()
    {
        foreach(var root in trailsForTree){root.sharedMaterial=jade;ShardlightHUD.PlayChime(4);yield return new WaitForSeconds(.18f);}
        for(float t=0;t<1;t+=Time.deltaTime*.65f){Open(Mathf.SmoothStep(0,1,t));yield return null;}
        Open(1); reward.gameObject.SetActive(true);
        ShardlightHUD.PlayChime(2); Say("The tree opens. Walk into the {Shard of Sight}.");
    }

    void Float(Transform t){motes.Add(t);origins.Add(t.position);}
    void Eyes(Transform t){
        for(int s=-1;s<=1;s+=2)
            Model("Eye",ball,P(s*.17f,-.46f,.06f),new Vector3(.105f,.24f,.1f),night,t);
    }

    void Woods()
    {
        var rand=new System.Random(751);
        float R()=> (float)rand.NextDouble();
        // Fixed perimeter trees keep trunks and low boughs out of approach lanes.
        Vector3[] trees = { sites[5]+up*4, P(-30,13), P(-31,22), P(-26,31),
            P(-18,34), P(-10,35), P(2,34), P(10,28), P(10,18), P(-25,6) };
        for(int i=0;i<trees.Length;i++){
            var p=trees[i];
            for(int j=0;j<6;j++){
                var dir=Quaternion.Euler(0,j*60+i*17,0)*north;
                var elbow=p+dir*1.2f+up*3.6f;
                var crown=p+Quaternion.Euler(0,43,0)*dir*4+up*(6+R()*3);
                Branch(p,elbow,i==0?1.65f:.78f,bark);
                Branch(elbow,crown,.51f,wood);
                Decor(ball,crown,new Vector3(6,2.8f,5),j%2==0?leaf:bark);
                Branch(crown,crown-up*3,.035f,leaf);
                Decor(crystal,crown-up*3,Vector3.one*.48f,j%2==0?jade:violet);
            }
        }
        for(int i=0;i<60;i++){
            var p=P(-29+R()*36,9+R()*25);
            // Keep decorative mushrooms and floating rocks clear of puzzle props.
            if(p.x>-1 && p.x<6 && p.z>12 && p.z<29)continue;
            if(System.Array.Exists(sites,v=>(v-p).sqrMagnitude<16) ||
               System.Array.Exists(bugs,v=>(v-p).sqrMagnitude<6) ||
               System.Array.Exists(lanterns,v=>(v-p).sqrMagnitude<6) ||
               System.Array.Exists(homes,v=>(v-p).sqrMagnitude<6) ||
               System.Array.Exists(switches,v=>(v-p).sqrMagnitude<6))continue;
            for(int j=0;j<3;j++){
                var foot=p+P(R(),R());
                float h=.12f+R()*.32f;
                Branch(foot,foot+up*h,.09f,wood);
                Decor(ball,foot+up*h,new Vector3(h,.52f*h,h),i%3==0?violet:jade);
            }
            if(i%3==0)Float(Model("Drifting basalt",crystal,p+up*(4+R()*3),Vector3.one*(1+R()*2),stone).transform);
            Float(Model("Spore",crystal,p+up*(.6f+R()*2),Vector3.one*.08f,gold).transform);
        }
        // The wisp stays in the village instead of leading the player to answers.
        var wisp=Model("Wisp",ball,sites[2]+P(2,1,2),new Vector3(.46f,.62f,.46f),violet);
        Eyes(wisp.transform);
        Float(wisp.transform);
    }

    void Start()
    {
        var audio=gameObject.AddComponent<AudioSource>();
        const int rate=16000;
        float[] samples=new float[rate*8];
        var random=new System.Random(47);
        float breeze=0;
        for(int i=0;i<samples.Length;i++){
            float t=i/(float)rate;
            breeze=.96f*breeze+.04f*((float)random.NextDouble()-.5f);
            samples[i]=breeze*(.33f+.17f*Mathf.Sin(t*Mathf.PI*.5f))+
                .018f*Mathf.Sin(2*Mathf.PI*330*t)*Mathf.Exp(-2*(t%4))*Mathf.Min(1,t%4*8);
        }
        wind=AudioClip.Create("Wind in the glass",samples.Length,1,rate,false);
        wind.SetData(samples,0);audio.clip=wind;audio.loop=true;audio.Play();
    }

    void Update()
    {
        var cam=Camera.main;
        if(!cam||ShardlightMenus.IsOpen||ShardMissions.Grace)return;
        var eye=cam.transform;
        var flat=eye.position;flat.y=0;
        float t=Time.time;
        for(int i=0;i<motes.Count;i++)
            motes[i].position=origins[i]+up*(.14f*Mathf.Sin(t*1.6f+i))+right*(.12f*Mathf.Cos(t+i));
        if(!greeted && count<5 && Vector3.Distance(flat,entry)<5){
            greeted=true;
            if(!introduced)Say("Rowan • Five crystals open the Ancient Tree. Ask me about the trials.");
        }
        if(held>=0){
            if(Vector3.Distance(flat,sites[3])>38){
                stones[held].transform.position=homes[held];
                stones[held].GetComponent<BoxCollider>().enabled=true;held=-1;
                Say("The stone returned to its hiding place.");
            }else stones[held].transform.position=eye.position+eye.forward*.86f-eye.up*.36f+eye.right*.34f;
        }
        if(sockets==5)return;
        int near=-1;
        for(int i=0;i<sites.Length;i++)
            if((i==5||!earned[i])&&Vector3.Distance(flat,sites[i])<4.4f)near=i;
        if(near!=nearby && t-lastHint>4){
            nearby=near;
            if(near>=0)Say(clues[near]);
        }
    }

    void OnDestroy()
    {
        foreach(var mesh in meshes) Destroy(mesh);
        foreach(var mat in surfaces) Destroy(mat);

        if(wind)Destroy(wind);
    }
}

public sealed class ForestNote : MonoBehaviour, IInteractable
{
    System.Action action;
    public string Prompt {get;private set;}
    public void Bind(string label,System.Action use){Prompt=label;action=use;}
    public void Interact(){action();}
}
