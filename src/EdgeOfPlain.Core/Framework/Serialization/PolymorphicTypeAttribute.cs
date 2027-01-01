using System;
using System.Text.Json.Nodes;

namespace EdgeOfPlain.Core.Framework.Serialization;

/// <summary>
/// Marks a base class or interface as participating in schema-registered JSON polymorphism
/// using a <c>"type"</c> discriminator property.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface, Inherited = false)]
public sealed class PolymorphicTypeAttribute : Attribute;

/// <summary>
/// Describes a derived type registered under a polymorphic base type in <see cref="SchemaRegistry"/>.
/// </summary>
public readonly record struct SchemaDerivedType(Type DerivedType, string Discriminator);

/// <summary>
/// Optional interface implemented by custom <see cref="System.Text.Json.Serialization.JsonConverter"/>s
/// to supply an accurate JSON Schema fragment when exporting schemas from <see cref="SchemaRegistry"/>.
/// </summary>
public interface IJsonSchemaProvider
{
	JsonObject? CreateSchema(Type targetType);
}
