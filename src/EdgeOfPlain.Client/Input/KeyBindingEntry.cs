using EdgeOfPlain.Client.Api.Input;

namespace EdgeOfPlain.Client.Input;

public readonly record struct KeyBindingEntry(InputChord Chord, string ActionId, InputTrigger Trigger);

public readonly record struct TriggeredAction(string ActionId, InputTrigger Trigger, InputChord Chord);
