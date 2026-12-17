using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.MapEditor.Services;
using FixedMathSharp;

namespace EdgeOfPlain.MapEditor.ViewModels;

public enum DefPropertyKind
{
    ReadOnly,
    Text,
    Bool,
    Number,
    Enum,
    Vector,
    TriggerValue,
    Reference,
}

/// <summary>
/// Edits one public writable property of a trigger event, condition or action. Definitions with
/// hand-made forms are edited directly; every other field, including mod-defined types, uses this
/// generic editor. String properties marked with <see cref="MapReferenceAttribute"/> become pickers.
/// </summary>
public sealed class DefPropertyViewModel : ObservableObject
{
    private readonly object _target;
    private readonly PropertyInfo _property;
    private readonly Action _edited;
    private readonly Func<MapReferenceKind, IReadOnlyList<string>>? _referenceOptions;
    private bool _refreshingReferenceOptions;

    public DefPropertyViewModel(
        object target,
        PropertyInfo property,
        Action edited,
        Func<MapReferenceKind, IReadOnlyList<string>>? referenceOptions = null)
    {
        _target = target;
        _property = property;
        _edited = edited;
        _referenceOptions = referenceOptions;
        Name = property.Name;

        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        var reference = property.GetCustomAttribute<MapReferenceAttribute>();
        if (type == typeof(string) && reference is not null)
        {
            Kind = DefPropertyKind.Reference;
            ReferenceKind = reference.Kind;
            RefreshReferenceOptions();
        }
        else if (type == typeof(string))
        {
            Kind = DefPropertyKind.Text;
        }
        else if (type == typeof(bool))
        {
            Kind = DefPropertyKind.Bool;
        }
        else if (type.IsEnum)
        {
            Kind = DefPropertyKind.Enum;
            foreach (var name in Enum.GetNames(type))
            {
                EnumLabels.Add(name);
            }
        }
        else if (type == typeof(Vector2d))
        {
            Kind = DefPropertyKind.Vector;
        }
        else if (type == typeof(TriggerValue))
        {
            Kind = DefPropertyKind.TriggerValue;
            RefreshValueLabels();
        }
        else if (IsNumeric(type))
        {
            Kind = DefPropertyKind.Number;
        }
        else
        {
            Kind = DefPropertyKind.ReadOnly;
        }

        Refresh();
    }

    public string Name { get; }

    public string Label
    {
        get
        {
            var key = Name switch
            {
                "Region" => "Trigger.Region",
                "Entity" => "Trigger.Entity",
                "At" => "Trigger.At",
                "Owner" => "Trigger.Owner",
                "Rotation" => "Trigger.Rotation",
                "Trigger" => "Trigger.TargetTrigger",
                "Variable" => "Trigger.Variable",
                "Value" => "Trigger.Value",
                _ => null,
            };

            return key is null ? Name : LocalizationService.Get(key);
        }
    }

    public DefPropertyKind Kind { get; }

    public bool IsText => Kind == DefPropertyKind.Text;

    public bool IsBool => Kind == DefPropertyKind.Bool;

    public bool IsNumber => Kind == DefPropertyKind.Number;

    public bool IsEnum => Kind == DefPropertyKind.Enum;

    public bool IsVector => Kind == DefPropertyKind.Vector;

    public bool IsTriggerValue => Kind == DefPropertyKind.TriggerValue;

    public bool IsReference => Kind == DefPropertyKind.Reference;

    public bool IsReadOnly => Kind == DefPropertyKind.ReadOnly;

    public MapReferenceKind? ReferenceKind { get; }

    public ObservableCollection<string> ReferenceOptions { get; } = [];

    public ObservableCollection<string> EnumLabels { get; } = [];

    public ObservableCollection<string> TriggerTypeLabels { get; } = [];

    public string ReferenceValue
    {
        get => IsReference ? Raw as string ?? string.Empty : string.Empty;
        set
        {
            if (!IsReference || _refreshingReferenceOptions)
            {
                return;
            }

            value ??= string.Empty;
            if (string.Equals(Raw as string ?? string.Empty, value, StringComparison.Ordinal))
            {
                return;
            }

            if (SetValue(value))
            {
                OnPropertyChanged();
                _edited();
            }
        }
    }

    public string TextValue
    {
        get => Raw as string ?? string.Empty;
        set
        {
            value ??= string.Empty;
            if (IsText && SetValue(value))
            {
                OnPropertyChanged();
                _edited();
            }
        }
    }

    public bool BoolValue
    {
        get => Raw is true;
        set
        {
            if (IsBool && SetValue(value))
            {
                OnPropertyChanged();
                _edited();
            }
        }
    }

    public decimal? NumberValue
    {
        get => IsNumber ? ToDecimal(Raw) : null;
        set
        {
            if (!IsNumber || value is null)
            {
                return;
            }

            if (SetValue(FromDecimal(value.Value)))
            {
                OnPropertyChanged();
                _edited();
            }
        }
    }

    public int EnumIndex
    {
        get
        {
            if (!IsEnum) return -1;
            var values = Enum.GetValues(_property.PropertyType);
            var current = Raw;
            for (var index = 0; index < values.Length; index++)
            {
                if (Equals(values.GetValue(index), current)) return index;
            }

            return 0;
        }
        set
        {
            if (!IsEnum || value < 0) return;
            var values = Enum.GetValues(_property.PropertyType);
            if (value >= values.Length) return;
            if (SetValue(values.GetValue(value)))
            {
                OnPropertyChanged();
                _edited();
            }
        }
    }

    public decimal? VectorX
    {
        get => Raw is Vector2d vector ? (decimal)vector.X : 0m;
        set
        {
            if (!IsVector || value is null) return;
            var vector = Raw is Vector2d current ? current : default;
            if (SetValue(new Vector2d((Fixed64)value.Value, vector.Y)))
            {
                OnPropertyChanged();
                _edited();
            }
        }
    }

    public decimal? VectorY
    {
        get => Raw is Vector2d vector ? (decimal)vector.Y : 0m;
        set
        {
            if (!IsVector || value is null) return;
            var vector = Raw is Vector2d current ? current : default;
            if (SetValue(new Vector2d(vector.X, (Fixed64)value.Value)))
            {
                OnPropertyChanged();
                _edited();
            }
        }
    }

    public bool IsTriggerBool => TriggerValueRaw.Type == TriggerVariableType.Bool;

    public bool IsTriggerInteger => !IsTriggerBool;

    public int TriggerTypeIndex
    {
        get => IsTriggerBool ? 0 : 1;
        set
        {
            if (!IsTriggerValue) return;
            var type = value == 1 ? TriggerVariableType.Integer : TriggerVariableType.Bool;
            if (TriggerValueRaw.Type == type) return;
            if (SetValue(TriggerValueHelper.Default(type)))
            {
                Refresh();
                _edited();
            }
        }
    }

    public bool TriggerBoolValue
    {
        get => IsTriggerBool && TriggerValueRaw.BoolValue;
        set
        {
            if (!IsTriggerValue || !IsTriggerBool) return;
            if (SetValue(TriggerValue.FromBool(value)))
            {
                OnPropertyChanged();
                _edited();
            }
        }
    }

    public decimal? TriggerIntValue
    {
        get => IsTriggerInteger ? TriggerValueRaw.IntValue : 0m;
        set
        {
            if (!IsTriggerValue || !IsTriggerInteger || value is null) return;
            if (SetValue(TriggerValue.FromInt((long)value.Value)))
            {
                OnPropertyChanged();
                _edited();
            }
        }
    }

    public string ReadOnlyValue => IsReadOnly
        ? Convert.ToString(Raw, CultureInfo.InvariantCulture) ?? string.Empty
        : string.Empty;

    public void Refresh()
    {
        OnPropertyChanged(string.Empty);
    }

    public void RefreshLocalization()
    {
        RefreshValueLabels();
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(TriggerTypeLabels));
    }

    public void RefreshReferenceOptions()
    {
        if (!IsReference || ReferenceKind is not { } kind)
        {
            return;
        }

        _refreshingReferenceOptions = true;
        try
        {
            SyncReferenceOptions(kind);
        }
        finally
        {
            _refreshingReferenceOptions = false;
        }

        OnPropertyChanged(nameof(ReferenceOptions));
        OnPropertyChanged(nameof(ReferenceValue));
    }

    public void RenameReference(MapReferenceKind kind, string oldId, string newId)
    {
        if (!IsReference || ReferenceKind != kind || string.IsNullOrEmpty(oldId))
        {
            return;
        }

        if (!string.Equals(Raw as string ?? string.Empty, oldId, StringComparison.Ordinal))
        {
            return;
        }

        var changed = false;
        _refreshingReferenceOptions = true;
        try
        {
            changed = SetValue(newId);
            if (changed)
            {
                SyncReferenceOptions(kind);
            }
        }
        finally
        {
            _refreshingReferenceOptions = false;
        }

        if (changed)
        {
            OnPropertyChanged(nameof(ReferenceValue));
            OnPropertyChanged(nameof(ReferenceOptions));
        }
    }

    private void SyncReferenceOptions(MapReferenceKind kind)
    {
        var current = Raw as string ?? string.Empty;
        var values = new List<string> { string.Empty };
        if (_referenceOptions is not null)
        {
            foreach (var option in _referenceOptions(kind))
            {
                if (string.IsNullOrEmpty(option) || values.Contains(option))
                {
                    continue;
                }

                values.Add(option);
            }
        }

        if (!string.IsNullOrEmpty(current) && !values.Contains(current))
        {
            values.Add(current);
        }

        Sync(ReferenceOptions, values);
    }

    private object? Raw => _property.GetValue(_target);

    private TriggerValue TriggerValueRaw => Raw is TriggerValue value ? value : default;

    private void RefreshValueLabels()
    {
        TriggerTypeLabels.Clear();
        TriggerTypeLabels.Add(LocalizationService.Get("Trigger.Type.Bool"));
        TriggerTypeLabels.Add(LocalizationService.Get("Trigger.Type.Integer"));
    }

    private bool SetValue(object? value)
    {
        try
        {
            _property.SetValue(_target, value);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool IsNumeric(Type type) =>
        type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte) ||
        type == typeof(sbyte) || type == typeof(uint) || type == typeof(ulong) || type == typeof(ushort) ||
        type == typeof(float) || type == typeof(double) || type == typeof(decimal) || type == typeof(Fixed64);

    private static decimal ToDecimal(object? value) => value switch
    {
        null => 0m,
        Fixed64 fixedValue => (decimal)fixedValue,
        _ => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
    };

    private object FromDecimal(decimal value)
    {
        var type = Nullable.GetUnderlyingType(_property.PropertyType) ?? _property.PropertyType;
        if (type == typeof(Fixed64)) return (Fixed64)value;
        if (type == typeof(float)) return (float)value;
        if (type == typeof(double)) return (double)value;
        if (type == typeof(decimal)) return value;
        return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
    }

    public static IReadOnlyList<DefPropertyViewModel> ForTarget(
        object target,
        Action edited,
        Func<MapReferenceKind, IReadOnlyList<string>>? referenceOptions = null)
    {
        var result = new System.Collections.Generic.List<DefPropertyViewModel>();
        foreach (var property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0) continue;
            if (property.DeclaringType == typeof(object)) continue;
            result.Add(new DefPropertyViewModel(target, property, edited, referenceOptions));
        }

        return result;
    }

    private static void Sync(ObservableCollection<string> target, List<string> values)
    {
        for (var index = target.Count - 1; index >= 0; index--)
        {
            if (!values.Contains(target[index]))
            {
                target.RemoveAt(index);
            }
        }

        for (var index = 0; index < values.Count; index++)
        {
            var value = values[index];
            if (index >= target.Count)
            {
                target.Add(value);
                continue;
            }

            if (target[index] == value)
            {
                continue;
            }

            var existing = target.IndexOf(value);
            if (existing >= 0)
            {
                target.Move(existing, index);
            }
            else
            {
                target.Insert(index, value);
            }
        }

        while (target.Count > values.Count)
        {
            target.RemoveAt(target.Count - 1);
        }
    }
}
