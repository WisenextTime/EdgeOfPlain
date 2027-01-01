using System;
using System.Text.Json.Serialization;
using EdgeOfPlain.Core.Framework.Serialization;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Definitions;

[ContentTypeName("resource")]
public class ResourceDef(string id) : ContentDef(id)
{
	public static Fixed64 UnlimitedStorageLimit => (Fixed64)(-1);

	public bool IsGlobal { get; set; }
	public bool CanBeNegative { get; set; }
	[JsonConverter(typeof(Fixed64Converter))]
	public Fixed64 StorageLimit
	{
		get;
		set
		{
			if (value < UnlimitedStorageLimit)
				throw new ArgumentOutOfRangeException(nameof(value), value,
					"Storage limit must be non-negative or -1 for unlimited.");
			field = value;
		}
	} = UnlimitedStorageLimit;
}
