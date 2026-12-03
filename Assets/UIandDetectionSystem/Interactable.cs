/// Anything the player can use with the Interact button (E / gamepad X / right trigger).
/// Put it on any object script; ShardlightMenus shows the prompt and calls Interact().
public interface IInteractable { string Prompt { get; } void Interact(); }
