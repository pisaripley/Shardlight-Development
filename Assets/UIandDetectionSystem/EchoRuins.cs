using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Each monument owns its controls. Completed monuments persist within a save slot;
// moving a tile or resetting a board never modifies another board.
public sealed class EchoRuins : MonoBehaviour
{
    const string Gate = "echoes:gate", Throne = "echoes:throne", Tomas = "echoes:tomas";
    static readonly string[] Names = { "I   /   NIGHTFALL", "II   /   THE BROKEN SEAL", "III   /   THE AQUEDUCT", "THE MIRRORED BELLS" };
    static readonly string[] Rules = {
        "Light every lamp. A press flips its cross.",
        "Slide 1 to 8 into reading order. Leave the last space empty.",
        "Join the two ports with a single path through every tile.",
        "Reverse the six notes. Mirror each bell across the center."
    };
    static readonly int[] Song = { 1, 3, 4, 2, 1, 4 };
    static readonly int[][] Initial = {
        new[]{0,0,1, 0,0,0, 1,0,0},
        new[]{6,5,1, 3,0,2, 4,7,8},
        new[]{5,3,3,5, 12,12,12,12, 5,12,6,10, 9,6,6,12}
    };
    static string Key(int i) => i==3 ? Throne : "echoes:stone"+i;
    static string Pair(int i) => Song[i*2]+"  "+Song[i*2+1];
    static int Restored {
        get { int n=0; for(int i=0;i<3;i++) if(Story.Has(Key(i)))n++; return n; }
    }

    static void CheckGate()
    {
        if(Story.Has(Tomas) && Restored==3)Story.Set(Gate);
    }

    public static void Build(string scene)
    {
        if(scene=="Ancient Ruins"){
            foreach(var npc in FindObjectsByType<NPCDialogue>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(npc.npcName=="Tomas") npc.onFinished.AddListener(()=>{
                    Story.Set(Tomas); CheckGate();
                    ShardlightHUD.ShowHint(Restored==3?"The old hall opens.":"Restore three monuments. Each will reveal two notes.",5);
                });
            Create(0,new Vector3(-28,0,-30),0);
            Create(1,new Vector3(23,0,-27),0);
            Create(2,new Vector3(-12,0,-46),180);
            CheckGate();
        }else if(scene=="Ruins Castle Interior"){
            if(ShardlightHUD.HasShard("Echo")) Story.Set(Throne);
            foreach(var shard in FindObjectsByType<ShardPickup>(FindObjectsInactive.Include,FindObjectsSortMode.None)){
                if(shard.shardName!="Echo")continue;
                shard.gameObject.SetActive(Story.Has(Throne)&&!ShardlightHUD.HasShard("Echo"));
                Create(3,new Vector3(0,0,5),0,shard);
                break;
            }
        }
    }

    static void Create(int id,Vector3 pos,float yaw,ShardPickup shard=null)
    {
        var board=new GameObject(Names[id]).AddComponent<EchoRuins>();
        board.transform.SetPositionAndRotation(pos,Quaternion.Euler(0,yaw,0));
        board.kind=id;
        board.reward=shard;
        board.Construct();
    }

    int kind, width, entered;
    int[] cells;
    bool done;
    ShardPickup reward;
    readonly List<Material> materials=new List<Material>();
    Material stone, brass, dark, amber, blue;
    TextMeshPro status, rule;
    readonly Renderer[] tiles=new Renderer[16];
    readonly TextMeshPro[] numbers=new TextMeshPro[16];
    readonly Renderer[,] pipes=new Renderer[16,4];
    readonly int[] input=new int[6];
    readonly AudioClip[] notes=new AudioClip[4];
    AudioSource speaker;
    static Vector3 V(float x,float y,float z=0)=>new Vector3(x,y,z);

    Material Surface(Color c,float glow=0)
    {
        var mat=new Material(Shader.Find("Universal Render Pipeline/Lit")){color=c,enableInstancing=true};
        if(glow>0){mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",c*glow);}
        materials.Add(mat);
        return mat;
    }

    Renderer Part(string label,Vector3 center,Vector3 size,Material mat,PrimitiveType shape=PrimitiveType.Cube)
    {
        var obj=GameObject.CreatePrimitive(shape);
        obj.name=label;
        obj.transform.SetParent(transform,false);
        obj.transform.localPosition=center;
        obj.transform.localScale=size;
        var c=obj.GetComponent<Collider>();
        c.enabled=false;
        var r=obj.GetComponent<Renderer>();
        r.sharedMaterial=mat;
        r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        return r;
    }

    TextMeshPro Text(string value, Vector3 p,float size, float length=2.7f)
    {
        var obj=new GameObject("Inscription");
        obj.transform.SetParent(transform,false);
        var t=obj.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta=new Vector2(length, size > 2f ? .5f : .32f);
        t.transform.localPosition=p;
        t.alignment=TextAlignmentOptions.Center;
        t.fontSize=size;
        t.color=new Color(1,.91f,.65f);
        t.text=value;
        return t;
    }

    void Bind(Renderer r,int id)
    {
        var c=r.GetComponent<Collider>();
        c.isTrigger=true; c.enabled=true;
        var key=r.gameObject.AddComponent<EchoKey>();
        key.board=this; key.index=id;
    }

    void Construct()
    {
        stone=Surface(new Color(.19f,.21f,.27f));
        brass=Surface(new Color(.58f,.34f,.12f));
        dark=Surface(new Color(.035f,.05f,.09f));
        amber=Surface(new Color(1,.48f,.08f),1.15f);
        blue=Surface(new Color(.06f,.83f,.93f),1.25f);
        done=Story.Has(Key(kind));
        width=kind==2?4:3;
        Part("Basalt",V(0,1.36f,.14f),V(2.88f,2.72f,.32f),stone);
        Part("Plinth",V(0,.14f),V(3.34f,.28f,.86f),stone);
        Part("Lintel",V(0,2.74f),V(3.38f,.14f,.57f),brass);
        for(int side=-1;side<=1;side+=2){
            Part("Column",V(side*1.43f,1.42f),V(.24f,1.34f,.24f),brass,PrimitiveType.Cylinder);
            Part("Finial",V(side*1.43f,2.94f),Vector3.one*.28f,amber).transform.localRotation=Quaternion.Euler(25,0,45);
        }
        Text(Names[kind],V(0,2.54f,-.05f),1.35f);
        rule=Text(Rules[kind],V(0,2.29f,-.06f),.91f,2.56f);
        status=Text("",V(0,.42f,-.1f),1.16f);
        if(kind==3)Bells();else Grid();
        var reset=Part("Reset",V(1.16f,.79f,-.16f),V(.37f,.34f,.24f),dark);
        Text("RESET",V(1.16f,.79f,-.294f),.88f,.36f);
        Bind(reset,-1);
        ResetBoard();
        if(done)Finish(false);
    }

    void Grid()
    {
        float spacing=width==4?.414f:.55f;
        for(int i=0;i<width*width;i++){
            Vector3 p=V((i%width-(width-1)*.5f)*spacing,1.36f+((width-1)*.5f-i/width)*spacing,-.115f);
            var tile=Part("Rune "+(i+1),p,V(spacing-.028f,spacing-.028f,.16f),dark);
            tiles[i]=tile; Bind(tile,i);
            if(kind==0){
                Part("Wick",p+V(0,0,-.1f),V(.145f,.145f,.04f),brass).transform.localRotation=Quaternion.Euler(0,0,45);
            }else if(kind==1)numbers[i]=Text("",p+V(0,0,-.1f),3,.42f);
            else for(int j=0;j<4;j++){
                bool horizontal=j%2!=0;
                var offset=Quaternion.Euler(0,0,-90*j)*Vector3.up*.094f;
                pipes[i,j]=Part("Conduit",p+offset+V(0,0,-.098f),
                    horizontal?V(.215f,.071f,.035f):V(.071f,.215f,.035f),amber);
            }
        }
        if(kind==2){
            Part("Source",V(-.955f,1.981f,-.21f),V(.24f,.11f,.045f),blue);
            Part("Outlet",V(.955f,1.981f,-.21f),V(.24f,.11f,.045f),blue);
        }
    }

    void Bells()
    {
        speaker=gameObject.AddComponent<AudioSource>();
        for(int i=0;i<3;i++)Text(new[]{"I","II","III"}[i]+"     "+Pair(i),V((i-1)*.82f,1.94f,-.09f),1.47f,.78f);
        Text("MIRROR      1  <>  4        2  <>  3",V(0,1.64f,-.08f),1.2f);
        for(int i=0;i<4;i++){
            var p=V((i-1.5f)*.49f,1.15f,-.16f);
            tiles[i]=Part("Bell "+(i+1),p,V(.44f,.64f,.25f),dark);
            Bind(tiles[i],i);
            Text((i+1).ToString(),p+V(0,0,-.14f),2.8f,.4f);
            const int rate=22050;
            float[] data=new float[rate];
            float freq=new[]{293.66f,369.99f,440f,587.33f}[i];
            for(int j=0;j<rate;j++){
                float t=(float)j/rate,a=2*Mathf.PI*freq*t;
                data[j]=(.32f*Mathf.Sin(a)+.11f*Mathf.Sin(a*2.01f))*Mathf.Exp(-5*t)*Mathf.Min(1,t*250);
            }
            notes[i]=AudioClip.Create("Echo "+i,rate,1,rate,false);
            notes[i].SetData(data,0);
        }
    }

    void ResetBoard()
    {
        entered=0;
        if(kind==3){
            for(int i=0;i<4;i++)tiles[i].sharedMaterial=dark;
            status.text="_   _   _   _   _   _";
        }else{
            cells=(int[])Initial[kind].Clone();
            Draw();
        }
    }

    public string Prompt(int i)
    {
        if(i<0)return "Reset this puzzle";
        switch(kind){
            case 0:return "Flip cross";
            case 1:return cells[i]==0?"Empty space":"Slide "+cells[i];
            case 2:return "Rotate channel";
            default:return "Ring bell "+(i+1);
        }
    }

    public void Press(int i)
    {
        if(done)return;
        if(i<0){ResetBoard();return;}
        if(kind==3){Ring(i);return;}
        if(kind==0){
            for(int j=0;j<9;j++)if(Adjacent(i,j)||i==j)cells[j]^=1;
        }else if(kind==1){
            int gap=Array.IndexOf(cells,0);
            if(!Adjacent(i,gap)){status.text="Only an adjacent tile can slide";return;}
            cells[gap]=cells[i]; cells[i]=0;
        }else cells[i]=((cells[i]<<1)|(cells[i]>>3))&15;
        if(Draw())Finish(true);
    }

    bool Adjacent(int i,int j)=>Math.Abs(i%width-j%width)+Math.Abs(i/width-j/width)==1;

    bool Draw()
    {
        int correct=0;
        if(kind==2)return Flow();
        for(int i=0;i<9;i++){
            if(kind==0){
                if(cells[i]==1)correct++;
                tiles[i].sharedMaterial=cells[i]==1?amber:dark;
            }else{
                numbers[i].text=cells[i]==0?"":cells[i].ToString();
                tiles[i].sharedMaterial=cells[i]==0?dark:brass;
                if(cells[i]==(i+1)%9)correct++;
            }
        }
        status.text=kind==0?correct+" / 9 lit":"1  2  3   /   4  5  6   /   7  8  _";
        return correct==9;
    }

    // Each piece has two ports, N/E/S/W = 1/2/4/8. Follow the inlet until
    // a leak or the outlet. A shortcut leaving any dry tiles is not a solution.
    bool Flow()
    {
        int seen=0, at=0, inbound=8, length=0;
        bool exit=false;
        while((seen&(1<<at))==0 && (cells[at]&inbound)!=0){
            seen|=1<<at; length++;
            int outbound=cells[at]^inbound;
            int next=at+(outbound==1?-4:outbound==2?1:outbound==4?4:-1);
            if(next<0||next>=16||!Adjacent(at,next)){exit=at==3&&outbound==2;break;}
            inbound=outbound==1?4:outbound==2?8:outbound==4?1:2;
            at=next;
        }
        for(int i=0;i<16;i++)for(int j=0;j<4;j++){
            pipes[i,j].enabled=(cells[i]&(1<<j))!=0;
            pipes[i,j].sharedMaterial=(seen&(1<<i))!=0?blue:amber;
        }
        status.text=length+" / 16 connected";
        return exit&&length==16;
    }

    void Ring(int i)
    {
        if(entered==6)ResetBoard();
        speaker.PlayOneShot(notes[i]);
        for(int j=0;j<4;j++)tiles[j].sharedMaterial=i==j?amber:dark;
        input[entered++]=i+1;
        status.text=string.Join("   ",Array.ConvertAll(input,x=>x.ToString()),0,entered);
        if(entered<6)return;
        for(int j=0;j<6;j++)if(input[j]!=5-Song[5-j]){
            status.text="The echo fades. Try again.";
            return;
        }
        Finish(true);
    }

    void Finish(bool fresh)
    {
        done=true;
        foreach(var key in GetComponentsInChildren<EchoKey>())key.GetComponent<Collider>().enabled=false;
        foreach(var tile in tiles)if(tile)tile.sharedMaterial=kind==2?dark:blue;
        if(kind==2)foreach(var pipe in pipes)pipe.enabled=false;
        if(kind==1)foreach(var n in numbers)if(n)n.text="";
        rule.text=kind==3?"The throne remembers.":"Inscription restored";
        status.text=kind==3?"ECHO RELEASED":"NOTES      "+Pair(kind);
        if(kind==3 && reward && !ShardlightHUD.HasShard("Echo"))reward.gameObject.SetActive(true);
        if(!fresh)return;
        Story.Set(Key(kind));
        CheckGate();
        ShardlightHUD.PlayChime(2);
        ShardlightHUD.ShowHint(kind==3?"The Shard of Echo wakes above the throne.":
            Restored+" / 3 restored. Notes "+Pair(kind)+(Story.Has(Gate)?"   The hall opens.":Restored==3?"   Speak to Tomas.":""),6);
    }

    void OnDestroy()
    {
        foreach(var clip in notes)if(clip)Destroy(clip);
        foreach(var mat in materials)Destroy(mat);
    }
}

public sealed class EchoKey : MonoBehaviour, IInteractable
{
    public EchoRuins board;
    public int index;
    public string Prompt=>board.Prompt(index);
    public void Interact()=>board.Press(index);
}
