using System;
using System.Collections.Generic;
using System.IO;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Resource;
using SFML.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Resource
{
	public sealed class UiFonts : IDisposable
	{
		private readonly Dictionary<string, Font> _fonts = new(StringComparer.OrdinalIgnoreCase);

		public UiFonts()
		{
			Pixel = Load("Pixel", new UPath("/Misc/Fonts/zpix.ttf"));
		}

		public Font Pixel { get; }

		public bool TryGet(string name, out Font font) => _fonts.TryGetValue(name, out font!);

		public void Dispose()
		{
			foreach (var font in _fonts.Values) font.Dispose();
			_fonts.Clear();
		}

		private Font Load(string name, UPath path)
		{
			using var stream = CoreAssets.Bootstrap.OpenReadShared(path);
			using var buffer = new MemoryStream();
			stream.CopyTo(buffer);

			var font = new Font(buffer.ToArray());
			font.SetSmooth(false);
			_fonts[name] = font;

			return font;
		}
	}
}