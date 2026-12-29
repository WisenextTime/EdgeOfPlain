using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Api.Rendering.RichText;

public enum RichTextSpanKind
{
	Text,
	Image
}

public readonly record struct RichTextSpan(RichTextSpanKind Kind, string Content, ColorF Color)
{
	public static RichTextSpan Text(string content, ColorF color) => new(RichTextSpanKind.Text, content, color);

	public static RichTextSpan Image(string id) => new(RichTextSpanKind.Image, id, ColorF.White);
}
