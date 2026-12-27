using System.Drawing;
using EdgeOfPlain.Core.Framework.Scenes;

namespace EdgeOfPlain.Core.Framework.Events;

public enum SceneChangeKind
{
	Push,
	Pop,
	Replace,
	ReplaceAll,
	PopTo,
	Clear,
}

public readonly record struct SceneChangedEvent(SceneChangeKind Kind, IScene? Previous, IScene? Current);

public readonly record struct WindowResizedEvent(Size Previous, Size Current);