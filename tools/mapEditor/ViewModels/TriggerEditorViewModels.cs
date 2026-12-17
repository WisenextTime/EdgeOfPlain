using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdgeOfPlain.Core.Content.Triggers.Actions;
using EdgeOfPlain.Core.Content.Triggers.Conditions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;
using FixedMathSharp;

namespace EdgeOfPlain.MapEditor.ViewModels;

/// <summary>The three lists of the trigger panel.</summary>
public enum TriggerPanelSection
{
    Regions,
    Variables,
    Triggers,
}

/// <summary>Shared plumbing of every editable row shown in the trigger panel.</summary>
public abstract class TriggerEditorItemViewModel(TriggerLayerViewModel layer) : ObservableObject
{
    public TriggerLayerViewModel Layer { get; } = layer;

    public virtual void RefreshLocalization()
    {
    }
}

internal static class TriggerValueHelper
{
    public static TriggerValue Default(TriggerVariableType type) =>
        type == TriggerVariableType.Integer ? TriggerValue.FromInt(0) : TriggerValue.FromBool(false);
}

/// <summary>One named area (point, rect or circle) in world units.</summary>
public sealed class RegionItemViewModel(TriggerLayerViewModel layer, RegionDef def) : TriggerEditorItemViewModel(layer)
{
    public RegionDef Def { get; } = def;

    public string Id
    {
        get => Def.Id;
        set
        {
            value ??= string.Empty;
            if (Def.Id == value)
            {
                return;
            }

            var old = Def.Id;
            Def.Id = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Display));
            Layer.OnRegionRenamed(this, old, value);
        }
    }

    public int ShapeIndex
    {
        get => Def.Shape switch
        {
            RectRegionShapeDef => 1,
            CircleRegionShapeDef => 2,
            _ => 0,
        };
        set
        {
            if (value < 0 || value > 2 || value == ShapeIndex)
            {
                return;
            }

            var position = Position;
            Def.Shape = value switch
            {
                1 => new RectRegionShapeDef { Position = position, Size = new Vector2d((Fixed64)64, (Fixed64)64) },
                2 => new CircleRegionShapeDef { Position = position, Radius = (Fixed64)64 },
                _ => new PointRegionShapeDef { Position = position },
            };

            OnPropertyChanged();
            OnPropertyChanged(nameof(IsPoint));
            OnPropertyChanged(nameof(IsRect));
            OnPropertyChanged(nameof(IsCircle));
            OnPropertyChanged(nameof(PositionX));
            OnPropertyChanged(nameof(PositionY));
            OnPropertyChanged(nameof(SizeX));
            OnPropertyChanged(nameof(SizeY));
            OnPropertyChanged(nameof(Radius));
            OnPropertyChanged(nameof(Display));
            OnPropertyChanged(nameof(Detail));
            Layer.OnRegionShapeChanged(this);
        }
    }

    public bool IsPoint => ShapeIndex == 0;

    public bool IsRect => ShapeIndex == 1;

    public bool IsCircle => ShapeIndex == 2;

    public decimal? PositionX
    {
        get => (decimal)Position.X;
        set
        {
            if (value is null)
            {
                return;
            }

            var position = Position;
            SetPosition(new Vector2d((Fixed64)value.Value, position.Y));
            NotifyGeometry();
        }
    }

    public decimal? PositionY
    {
        get => (decimal)Position.Y;
        set
        {
            if (value is null)
            {
                return;
            }

            var position = Position;
            SetPosition(new Vector2d(position.X, (Fixed64)value.Value));
            NotifyGeometry();
        }
    }

    public decimal? SizeX
    {
        get => Def.Shape is RectRegionShapeDef rect ? (decimal)rect.Size.X : 0m;
        set
        {
            if (value is null || Def.Shape is not RectRegionShapeDef rect)
            {
                return;
            }

            rect.Size = new Vector2d((Fixed64)value.Value, rect.Size.Y);
            NotifyGeometry();
        }
    }

    public decimal? SizeY
    {
        get => Def.Shape is RectRegionShapeDef rect ? (decimal)rect.Size.Y : 0m;
        set
        {
            if (value is null || Def.Shape is not RectRegionShapeDef rect)
            {
                return;
            }

            rect.Size = new Vector2d(rect.Size.X, (Fixed64)value.Value);
            NotifyGeometry();
        }
    }

    public decimal? Radius
    {
        get => Def.Shape is CircleRegionShapeDef circle ? (decimal)circle.Radius : 0m;
        set
        {
            if (value is null || Def.Shape is not CircleRegionShapeDef circle)
            {
                return;
            }

            circle.Radius = (Fixed64)value.Value;
            NotifyGeometry();
        }
    }

    public string Display
    {
        get
        {
            var name = string.IsNullOrWhiteSpace(Def.Id) ? LocalizationService.Get("Trigger.Unnamed") : Def.Id;
            return $"{name} · {Layer.ShapeLabel(ShapeIndex)}";
        }
    }

    public string Detail => Def.Shape switch
    {
        PointRegionShapeDef point => $"{Format(point.Position.X)}, {Format(point.Position.Y)}",
        RectRegionShapeDef rect => $"{Format(rect.Position.X)}, {Format(rect.Position.Y)} · {Format(rect.Size.X)} × {Format(rect.Size.Y)}",
        CircleRegionShapeDef circle => $"{Format(circle.Position.X)}, {Format(circle.Position.Y)} · r {Format(circle.Radius)}",
        _ => string.Empty,
    };

    public override void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Display));
        OnPropertyChanged(nameof(Detail));
    }

    /// <summary>Moves the region's anchor (or centre, for circles) to a new world position.</summary>
    public void MoveTo(double x, double y)
    {
        var target = new Vector2d((Fixed64)Math.Round((decimal)x, 2), (Fixed64)Math.Round((decimal)y, 2));
        var position = Position;
        if ((decimal)position.X == (decimal)target.X && (decimal)position.Y == (decimal)target.Y)
        {
            return;
        }

        SetPosition(target);
        NotifyGeometry();
    }

    private Vector2d Position => Def.Shape switch
    {
        PointRegionShapeDef point => point.Position,
        RectRegionShapeDef rect => rect.Position,
        CircleRegionShapeDef circle => circle.Position,
        _ => default,
    };

    private void SetPosition(Vector2d position)
    {
        switch (Def.Shape)
        {
            case PointRegionShapeDef point:
                point.Position = position;
                break;
            case RectRegionShapeDef rect:
                rect.Position = position;
                break;
            case CircleRegionShapeDef circle:
                circle.Position = position;
                break;
        }
    }

    private void NotifyGeometry()
    {
        OnPropertyChanged(nameof(PositionX));
        OnPropertyChanged(nameof(PositionY));
        OnPropertyChanged(nameof(SizeX));
        OnPropertyChanged(nameof(SizeY));
        OnPropertyChanged(nameof(Radius));
        OnPropertyChanged(nameof(Detail));
        Layer.OnRegionGeometryChanged(this);
    }

    private static string Format(Fixed64 value) =>
        ((decimal)value).ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>One trigger variable and its initial value.</summary>
public sealed class VariableItemViewModel(TriggerLayerViewModel layer, VariableDef def) : TriggerEditorItemViewModel(layer)
{
    public VariableDef Def { get; } = def;

    public string Id
    {
        get => Def.Id;
        set
        {
            value ??= string.Empty;
            if (Def.Id == value)
            {
                return;
            }

            var old = Def.Id;
            Def.Id = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Display));
            Layer.OnVariableRenamed(this, old, value);
        }
    }

    public int TypeIndex
    {
        get => Def.InitialValue.Type == TriggerVariableType.Integer ? 1 : 0;
        set
        {
            if (value < 0 || value > 1 || value == TypeIndex)
            {
                return;
            }

            Def.InitialValue = value == 1 ? TriggerValue.FromInt(0) : TriggerValue.FromBool(false);
            OnPropertyChanged(nameof(TypeIndex));
            OnPropertyChanged(nameof(IsBool));
            OnPropertyChanged(nameof(IsInteger));
            OnPropertyChanged(nameof(BoolValue));
            OnPropertyChanged(nameof(IntValue));
            OnPropertyChanged(nameof(Display));
            OnPropertyChanged(nameof(Detail));
            Layer.OnVariableChanged(this);
        }
    }

    public bool IsBool => TypeIndex == 0;

    public bool IsInteger => TypeIndex == 1;

    public bool BoolValue
    {
        get => Def.InitialValue.Type == TriggerVariableType.Bool && Def.InitialValue.BoolValue;
        set
        {
            if (Def.InitialValue.Type != TriggerVariableType.Bool)
            {
                return;
            }

            Def.InitialValue = TriggerValue.FromBool(value);
            OnPropertyChanged(nameof(Display));
            OnPropertyChanged(nameof(Detail));
            Layer.OnVariableChanged(this);
        }
    }

    public decimal? IntValue
    {
        get => Def.InitialValue.Type == TriggerVariableType.Integer ? Def.InitialValue.IntValue : 0m;
        set
        {
            if (value is null || Def.InitialValue.Type != TriggerVariableType.Integer)
            {
                return;
            }

            Def.InitialValue = TriggerValue.FromInt((long)value.Value);
            OnPropertyChanged(nameof(Display));
            OnPropertyChanged(nameof(Detail));
            Layer.OnVariableChanged(this);
        }
    }

    public string Display
    {
        get
        {
            var name = string.IsNullOrWhiteSpace(Def.Id) ? LocalizationService.Get("Trigger.Unnamed") : Def.Id;
            return $"{name} = {Def.InitialValue}";
        }
    }

    public override void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Display));
        OnPropertyChanged(nameof(Detail));
    }

    public string Detail => string.Concat(
        LocalizationService.Get(Def.InitialValue.Type == TriggerVariableType.Integer ? "Trigger.Type.Integer" : "Trigger.Type.Bool"),
        " · ",
        Def.InitialValue);
}

/// <summary>One trigger row; owns the editable views of its events, conditions and actions.</summary>
public sealed partial class TriggerItemViewModel : TriggerEditorItemViewModel
{
    public TriggerItemViewModel(TriggerLayerViewModel layer, TriggerDef def)
        : base(layer)
    {
        Def = def;

        foreach (var item in def.Events)
        {
            Events.Add(new EventItemViewModel(this, item));
        }

        foreach (var item in def.Conditions)
        {
            Conditions.Add(new ConditionItemViewModel(this, item));
        }

        foreach (var item in def.Actions)
        {
            Actions.Add(new ActionItemViewModel(this, item));
        }
    }

    public TriggerDef Def { get; }

    public ObservableCollection<EventItemViewModel> Events { get; } = [];

    public ObservableCollection<ConditionItemViewModel> Conditions { get; } = [];

    public ObservableCollection<ActionItemViewModel> Actions { get; } = [];

    public string Id
    {
        get => Def.Id;
        set
        {
            value ??= string.Empty;
            if (Def.Id == value)
            {
                return;
            }

            var old = Def.Id;
            Def.Id = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Display));
            Layer.OnTriggerRenamed(this, old, value);
        }
    }

    public bool Enabled
    {
        get => Def.Enabled;
        set
        {
            if (Def.Enabled == value)
            {
                return;
            }

            Def.Enabled = value;
            OnPropertyChanged();
            Layer.OnRowEdited();
        }
    }

    public int ModeIndex
    {
        get => (int)Def.Mode;
        set
        {
            if (value < 0 || value > 1 || value == ModeIndex)
            {
                return;
            }

            Def.Mode = value == 1 ? TriggerMode.Once : TriggerMode.Repeatable;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Display));
            OnPropertyChanged(nameof(Detail));
            Layer.OnRowEdited();
        }
    }

    public string Display
    {
        get
        {
            var name = string.IsNullOrWhiteSpace(Def.Id) ? LocalizationService.Get("Trigger.Unnamed") : Def.Id;
            return $"{name} · {Layer.ModeLabel(ModeIndex)}";
        }
    }

    public string Detail => LocalizationService.Format("Trigger.ItemCounts", Events.Count, Conditions.Count, Actions.Count);

    public override void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Display));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(ModeIndex));

        foreach (var item in Events)
        {
            item.RefreshLocalization();
        }

        foreach (var item in Conditions)
        {
            item.RefreshLocalization();
        }

        foreach (var item in Actions)
        {
            item.RefreshLocalization();
        }
    }

    public void AddEvent(Type type)
    {
        if (!typeof(TriggerEventDef).IsAssignableFrom(type))
        {
            return;
        }

        var def = CreateDef<TriggerEventDef>(type);
        if (def is null)
        {
            return;
        }

        Def.Events.Add(def);
        Events.Add(new EventItemViewModel(this, def));
        NotifyCountsChanged();
        Layer.OnRowEdited();
    }

    public void RemoveEvent(EventItemViewModel item)
    {
        Def.Events.Remove(item.Def);
        Events.Remove(item);
        NotifyCountsChanged();
        Layer.OnRowEdited();
    }

    [RelayCommand]
    public void AddCondition() => AddCondition(typeof(VariableCompareConditionDef));

    public void AddCondition(Type type)
    {
        if (!typeof(TriggerConditionDef).IsAssignableFrom(type))
        {
            return;
        }

        TriggerConditionDef? def;
        if (type == typeof(VariableCompareConditionDef))
        {
            var variable = Layer.FirstVariable();
            def = new VariableCompareConditionDef
            {
                Variable = variable?.Id ?? string.Empty,
                Operator = TriggerComparison.Equal,
                Value = variable is null ? TriggerValue.FromBool(false) : TriggerValueHelper.Default(variable.InitialValue.Type),
            };
        }
        else
        {
            def = CreateDef<TriggerConditionDef>(type);
        }

        if (def is null)
        {
            return;
        }

        Def.Conditions.Add(def);
        Conditions.Add(new ConditionItemViewModel(this, def));
        NotifyCountsChanged();
        Layer.OnRowEdited();
    }

    public void RemoveCondition(ConditionItemViewModel item)
    {
        Def.Conditions.Remove(item.Def);
        Conditions.Remove(item);
        NotifyCountsChanged();
        Layer.OnRowEdited();
    }

    [RelayCommand]
    public void AddAction(string? kind)
    {
        var type = kind switch
        {
            "setVariable" => typeof(SetVariableActionDef),
            "callTrigger" => typeof(CallTriggerActionDef),
            _ => typeof(SpawnUnitActionDef),
        };
        AddAction(type);
    }

    public void AddAction(Type type)
    {
        if (!typeof(TriggerActionDef).IsAssignableFrom(type))
        {
            return;
        }

        TriggerActionDef? def;
        if (type == typeof(SetVariableActionDef))
        {
            var variable = Layer.FirstVariable();
            def = new SetVariableActionDef
            {
                Variable = variable?.Id ?? string.Empty,
                Value = variable is null ? TriggerValue.FromBool(false) : TriggerValueHelper.Default(variable.InitialValue.Type),
            };
        }
        else if (type == typeof(CallTriggerActionDef))
        {
            var target = DefList().FirstOrDefault(item => !ReferenceEquals(item, Def));
            def = new CallTriggerActionDef { Trigger = target?.Id ?? string.Empty };
        }
        else if (type == typeof(SpawnUnitActionDef))
        {
            var at = Layer.PointRegionIds.FirstOrDefault() ?? string.Empty;
            def = new SpawnUnitActionDef { Entity = string.Empty, At = at, Owner = 0, Rotation = Fixed64.Zero };
        }
        else
        {
            def = CreateDef<TriggerActionDef>(type);
        }

        if (def is null)
        {
            return;
        }

        Def.Actions.Add(def);
        Actions.Add(new ActionItemViewModel(this, def));
        NotifyCountsChanged();
        Layer.OnRowEdited();
    }

    public void RemoveAction(ActionItemViewModel item)
    {
        Def.Actions.Remove(item.Def);
        Actions.Remove(item);
        NotifyCountsChanged();
        Layer.OnRowEdited();
    }

    private IEnumerable<TriggerDef> DefList() => Layer.Document.Triggers;

    private static T? CreateDef<T>(Type type) where T : class
    {
        try
        {
            return Activator.CreateInstance(type) as T;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void NotifyCountsChanged() => OnPropertyChanged(nameof(Detail));
}

/// <summary>One trigger event. Built-in events have no fields; other types use the generic property list.</summary>
public sealed partial class EventItemViewModel : TriggerEditorItemViewModel
{
    private readonly TriggerItemViewModel _owner;

    public EventItemViewModel(TriggerItemViewModel owner, TriggerEventDef def)
        : base(owner.Layer)
    {
        _owner = owner;
        Def = def;
        if (def is not MapStartEventDef and not NeverEventDef)
        {
            foreach (var property in DefPropertyViewModel.ForTarget(def, Layer.OnRowEdited, Layer.GetReferenceOptions))
            {
                Properties.Add(property);
            }
        }
    }

    public TriggerEventDef Def { get; }

    public string Header => TriggerTypeCatalog.EventLabel(Def.GetType());

    public string Display => Header;

    public ObservableCollection<DefPropertyViewModel> Properties { get; } = [];

    public override void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(Display));

        foreach (var property in Properties)
        {
            property.RefreshLocalization();
        }
    }

    [RelayCommand]
    private void Remove() => _owner.RemoveEvent(this);
}

/// <summary>One condition. Built-in variableCompare has its own form, other types use the generic property list.</summary>
public sealed partial class ConditionItemViewModel : TriggerEditorItemViewModel
{
    private readonly TriggerItemViewModel _owner;

    public ConditionItemViewModel(TriggerItemViewModel owner, TriggerConditionDef def)
        : base(owner.Layer)
    {
        _owner = owner;
        Def = def;
        if (def is not VariableCompareConditionDef)
        {
            foreach (var property in DefPropertyViewModel.ForTarget(def, Layer.OnRowEdited, Layer.GetReferenceOptions))
            {
                Properties.Add(property);
            }
        }
    }

    public TriggerConditionDef Def { get; }

    public bool IsVariableCompare => Def is VariableCompareConditionDef;

    public string Header => TriggerTypeCatalog.ConditionLabel(Def.GetType());

    public ObservableCollection<DefPropertyViewModel> Properties { get; } = [];

    public bool HasProperties => Properties.Count > 0;

    private VariableCompareConditionDef? Compare => Def as VariableCompareConditionDef;

    public string Variable
    {
        get => Compare?.Variable ?? string.Empty;
        set
        {
            if (Compare is not { } compare) return;
            value ??= string.Empty;
            if (compare.Variable == value)
            {
                return;
            }

            compare.Variable = value;
            OnPropertyChanged();
            NormalizeValue();
            Layer.OnRowEdited();
        }
    }

    public int OperatorIndex
    {
        get => Compare is { } compare ? (int)compare.Operator : -1;
        set
        {
            if (Compare is not { } compare) return;
            if (value < 0 || value > 5 || value == OperatorIndex)
            {
                return;
            }

            compare.Operator = (TriggerComparison)value;
            OnPropertyChanged();
            Layer.OnRowEdited();
        }
    }

    public bool IsValueBool => ValueType == TriggerVariableType.Bool;

    public bool IsValueInteger => !IsValueBool;

    public bool BoolValue
    {
        get => Compare is { } compare && compare.Value.Type == TriggerVariableType.Bool && compare.Value.BoolValue;
        set
        {
            if (Compare is not { } compare) return;
            compare.Value = TriggerValue.FromBool(value);
            OnPropertyChanged();
            Layer.OnRowEdited();
        }
    }

    public decimal? IntValue
    {
        get => Compare is { } compare && compare.Value.Type == TriggerVariableType.Integer ? compare.Value.IntValue : 0m;
        set
        {
            if (Compare is not { } compare || value is null)
            {
                return;
            }

            compare.Value = TriggerValue.FromInt((long)value.Value);
            OnPropertyChanged();
            Layer.OnRowEdited();
        }
    }

    private TriggerVariableType ValueType =>
        Compare is { } compare ? Layer.FindVariableType(compare.Variable) ?? compare.Value.Type : TriggerVariableType.Bool;

    /// <summary>Re-aligns the value type when the selected variable's type changed.</summary>
    public void RefreshValueKind()
    {
        if (Compare is not { } compare) return;
        var type = Layer.FindVariableType(compare.Variable);
        if (type is { } expected && compare.Value.Type != expected)
        {
            compare.Value = TriggerValueHelper.Default(expected);
            NotifyValueKind();
        }
    }

    public void SetVariableFromRename(string id)
    {
        if (Compare is not { } compare) return;
        compare.Variable = id;
        OnPropertyChanged(nameof(Variable));
    }

    public override void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(Variable));
        OnPropertyChanged(nameof(OperatorIndex));

        foreach (var property in Properties)
        {
            property.RefreshLocalization();
        }
    }

    private void NormalizeValue()
    {
        if (Compare is not { } compare) return;
        var type = Layer.FindVariableType(compare.Variable);
        if (type is { } expected && compare.Value.Type != expected)
        {
            compare.Value = TriggerValueHelper.Default(expected);
        }

        NotifyValueKind();
    }

    private void NotifyValueKind()
    {
        OnPropertyChanged(nameof(IsValueBool));
        OnPropertyChanged(nameof(IsValueInteger));
        OnPropertyChanged(nameof(BoolValue));
        OnPropertyChanged(nameof(IntValue));
    }

    [RelayCommand]
    private void Remove() => _owner.RemoveCondition(this);
}

/// <summary>One trigger action: spawn unit, set variable or call trigger.</summary>
public sealed partial class ActionItemViewModel : TriggerEditorItemViewModel
{
    private readonly TriggerItemViewModel _owner;

    public ActionItemViewModel(TriggerItemViewModel owner, TriggerActionDef def)
        : base(owner.Layer)
    {
        _owner = owner;
        Def = def;
        if (def is not SetVariableActionDef)
        {
            foreach (var property in DefPropertyViewModel.ForTarget(def, Layer.OnRowEdited, Layer.GetReferenceOptions))
            {
                Properties.Add(property);
            }
        }
    }

    public TriggerActionDef Def { get; }

    public bool IsSpawnUnit => Def is SpawnUnitActionDef;

    public bool IsSetVariable => Def is SetVariableActionDef;

    public bool IsCallTrigger => Def is CallTriggerActionDef;

    public bool IsCustom => Def is not (SpawnUnitActionDef or SetVariableActionDef or CallTriggerActionDef);

    public string Header => TriggerTypeCatalog.ActionLabel(Def.GetType());

    public ObservableCollection<DefPropertyViewModel> Properties { get; } = [];

    public bool HasProperties => Properties.Count > 0;

    public string Variable
    {
        get => Def is SetVariableActionDef action ? action.Variable : string.Empty;
        set
        {
            if (Def is not SetVariableActionDef action || action.Variable == value)
            {
                return;
            }

            action.Variable = value ?? string.Empty;
            OnPropertyChanged();
            NormalizeValue();
            Layer.OnRowEdited();
        }
    }

    public bool IsValueBool => ValueType == TriggerVariableType.Bool;

    public bool IsValueInteger => !IsValueBool;

    public bool BoolValue
    {
        get => Def is SetVariableActionDef { Value.Type: TriggerVariableType.Bool } action && action.Value.BoolValue;
        set
        {
            if (Def is not SetVariableActionDef action)
            {
                return;
            }

            action.Value = TriggerValue.FromBool(value);
            OnPropertyChanged();
            Layer.OnRowEdited();
        }
    }

    public decimal? IntValue
    {
        get => Def is SetVariableActionDef { Value.Type: TriggerVariableType.Integer } action ? action.Value.IntValue : 0m;
        set
        {
            if (value is null || Def is not SetVariableActionDef action)
            {
                return;
            }

            action.Value = TriggerValue.FromInt((long)value.Value);
            OnPropertyChanged();
            Layer.OnRowEdited();
        }
    }

    private TriggerVariableType ValueType => Def is SetVariableActionDef action
        ? Layer.FindVariableType(action.Variable) ?? action.Value.Type
        : TriggerVariableType.Bool;

    public void RefreshValueKind()
    {
        if (Def is not SetVariableActionDef action)
        {
            return;
        }

        var type = Layer.FindVariableType(action.Variable);
        if (type is { } expected && action.Value.Type != expected)
        {
            action.Value = TriggerValueHelper.Default(expected);
            NotifyValueKind();
        }
    }

    public void SetVariableFromRename(string id)
    {
        if (Def is SetVariableActionDef action)
        {
            action.Variable = id;
            OnPropertyChanged(nameof(Variable));
        }
    }

    public override void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Header));
        foreach (var property in Properties)
        {
            property.RefreshLocalization();
        }
    }

    private void NormalizeValue()
    {
        if (Def is SetVariableActionDef action)
        {
            var type = Layer.FindVariableType(action.Variable);
            if (type is { } expected && action.Value.Type != expected)
            {
                action.Value = TriggerValueHelper.Default(expected);
            }
        }

        NotifyValueKind();
    }

    private void NotifyValueKind()
    {
        OnPropertyChanged(nameof(IsValueBool));
        OnPropertyChanged(nameof(IsValueInteger));
        OnPropertyChanged(nameof(BoolValue));
        OnPropertyChanged(nameof(IntValue));
    }

    [RelayCommand]
    private void Remove() => _owner.RemoveAction(this);
}

/// <summary>Editing state of the map's trigger layer: regions, variables and triggers.</summary>
public sealed partial class TriggerLayerViewModel : ObservableObject
{
    private readonly MapEditorViewModel _owner;

    public TriggerLayerViewModel(MapEditorViewModel owner, MapDocument document)
    {
        _owner = owner;
        _owner.PropertyChanged += OnOwnerPropertyChanged;
        Document = document;

        foreach (var def in document.Regions)
        {
            Regions.Add(new RegionItemViewModel(this, def));
        }

        foreach (var def in document.Variables)
        {
            Variables.Add(new VariableItemViewModel(this, def));
        }

        foreach (var def in document.Triggers)
        {
            Triggers.Add(new TriggerItemViewModel(this, def));
        }

        RebuildRegionOptions();
        RebuildVariableOptions();
        RebuildTriggerOptions();
        RefreshReferenceProperties();
        RebuildLabels();

        SelectedRegion = Regions.FirstOrDefault();
        SelectedVariable = Variables.FirstOrDefault();
        SelectedTrigger = Triggers.FirstOrDefault();

        Validate();
    }

    public MapDocument Document { get; }

    public ObservableCollection<RegionItemViewModel> Regions { get; } = [];

    public ObservableCollection<VariableItemViewModel> Variables { get; } = [];

    public ObservableCollection<TriggerItemViewModel> Triggers { get; } = [];

    public ObservableCollection<string> VariableIds { get; } = [];

    public ObservableCollection<string> RegionIds { get; } = [];

    public ObservableCollection<string> PointRegionIds { get; } = [];

    public ObservableCollection<string> TriggerIds { get; } = [];

    public ObservableCollection<string> RegionShapeLabels { get; } = [];

    public ObservableCollection<string> VariableTypeLabels { get; } = [];

    public ObservableCollection<string> OperatorLabels { get; } = [];

    public ObservableCollection<string> ModeLabels { get; } = [];

    public ObservableCollection<string> Issues { get; } = [];

    [ObservableProperty]
    public partial TriggerPanelSection SelectedSection { get; set; } = TriggerPanelSection.Regions;

    [ObservableProperty]
    public partial RegionItemViewModel? SelectedRegion { get; set; }

    [ObservableProperty]
    public partial VariableItemViewModel? SelectedVariable { get; set; }

    [ObservableProperty]
    public partial TriggerItemViewModel? SelectedTrigger { get; set; }

    /// <summary>True while the next left click on the map places a new region.</summary>
    [ObservableProperty]
    public partial bool IsPlacingRegion { get; set; }

    /// <summary>Shape kind of the region waiting to be placed: point, rect or circle.</summary>
    [ObservableProperty]
    public partial string PendingRegionShapeKind { get; set; } = "point";

    public bool IsRegionsSection => SelectedSection == TriggerPanelSection.Regions;

    public bool IsVariablesSection => SelectedSection == TriggerPanelSection.Variables;

    public bool IsTriggersSection => SelectedSection == TriggerPanelSection.Triggers;

    public bool HasSelectedRegion => SelectedRegion is not null;

    public bool HasSelectedVariable => SelectedVariable is not null;

    public bool HasSelectedTrigger => SelectedTrigger is not null;

    public string SelectedRegionId => SelectedRegion?.Id ?? string.Empty;

    public string RegionsSummary => LocalizationService.Format("Trigger.RegionCount", Regions.Count);

    public string VariablesSummary => LocalizationService.Format("Trigger.VariableCount", Variables.Count);

    public string TriggersSummary => LocalizationService.Format("Trigger.TriggerCount", Triggers.Count);

    public bool HasIssues => Issues.Count > 0;

    public string IssuesTitle => LocalizationService.Format("Trigger.IssuesTitle", Issues.Count);

    public string ShapeLabel(int index) =>
        index >= 0 && index < RegionShapeLabels.Count ? RegionShapeLabels[index] : string.Empty;

    public string ModeLabel(int index) =>
        index >= 0 && index < ModeLabels.Count ? ModeLabels[index] : string.Empty;

    public TriggerVariableType? FindVariableType(string id)
    {
        foreach (var variable in Document.Variables)
        {
            if (variable.Id == id)
            {
                return variable.InitialValue.Type;
            }
        }

        return null;
    }

    public IReadOnlyList<string> GetReferenceOptions(MapReferenceKind kind) => kind switch
    {
        MapReferenceKind.Region => RegionIds,
        MapReferenceKind.PointRegion => PointRegionIds,
        MapReferenceKind.Trigger => TriggerIds,
        MapReferenceKind.Entity => ListEntityReferences(),
        _ => Array.Empty<string>(),
    };

    public VariableDef? FirstVariable() => Document.Variables.FirstOrDefault();

    public double UiScale => _owner.UiScale;

    private void OnOwnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MapEditorViewModel.UiScale))
        {
            OnPropertyChanged(nameof(UiScale));
        }
    }

    public override string ToString() => nameof(TriggerLayerViewModel);

    public void Validate()
    {
        var issues = TriggerValidator.Validate(Document);
        Issues.Clear();
        foreach (var issue in issues)
        {
            Issues.Add(issue);
        }

        OnPropertyChanged(nameof(HasIssues));
        OnPropertyChanged(nameof(IssuesTitle));
    }

    public void RefreshLocalization()
    {
        RebuildLabels();

        foreach (var item in Regions)
        {
            item.RefreshLocalization();
        }

        foreach (var item in Variables)
        {
            item.RefreshLocalization();
        }

        foreach (var item in Triggers)
        {
            item.RefreshLocalization();
        }

        OnPropertyChanged(nameof(RegionsSummary));
        OnPropertyChanged(nameof(VariablesSummary));
        OnPropertyChanged(nameof(TriggersSummary));
        Validate();
    }

    [RelayCommand]
    private void SetSection(string? name)
    {
        if (Enum.TryParse<TriggerPanelSection>(name, out var section))
        {
            SelectedSection = section;
        }
    }

    [RelayCommand]
    public void AddRegion() => AddRegion("point");

    public void AddRegion(string? shapeKind)
    {
        IsPlacingRegion = false;
        AddRegionWithShape(CreateRegionShape(NormalizeShapeKind(shapeKind), 0, 0));
    }

    /// <summary>Starts click-to-place mode; the canvas calls <see cref="PlaceRegionAt"/> on click.</summary>
    public void BeginRegionPlacement(string? shapeKind)
    {
        PendingRegionShapeKind = NormalizeShapeKind(shapeKind);
        SelectedSection = TriggerPanelSection.Regions;
        IsPlacingRegion = true;
    }

    [RelayCommand]
    public void CancelRegionPlacement()
    {
        IsPlacingRegion = false;
        PendingRegionShapeKind = "point";
    }

    /// <summary>Creates the pending region centred on the clicked world position.</summary>
    public void PlaceRegionAt(double x, double y)
    {
        var shape = CreateRegionShape(PendingRegionShapeKind, x, y);
        IsPlacingRegion = false;
        PendingRegionShapeKind = "point";
        AddRegionWithShape(shape);
    }

    public void SelectRegion(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        var item = Regions.FirstOrDefault(region => string.Equals(region.Def.Id, id, StringComparison.Ordinal));
        if (item is null)
        {
            return;
        }

        SelectedSection = TriggerPanelSection.Regions;
        SelectedRegion = item;
    }

    public void MoveRegion(string? id, double x, double y)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        Regions.FirstOrDefault(region => string.Equals(region.Def.Id, id, StringComparison.Ordinal))
            ?.MoveTo(x, y);
    }

    private static string NormalizeShapeKind(string? shapeKind) => shapeKind switch
    {
        "rect" => "rect",
        "circle" => "circle",
        _ => "point",
    };

    private static RegionShapeDef CreateRegionShape(string shapeKind, double x, double y)
    {
        var point = new Vector2d(
            (Fixed64)Math.Round((decimal)x, 2),
            (Fixed64)Math.Round((decimal)y, 2));
        return shapeKind switch
        {
            "rect" => new RectRegionShapeDef
            {
                Position = point - new Vector2d((Fixed64)32, (Fixed64)32),
                Size = new Vector2d((Fixed64)64, (Fixed64)64),
            },
            "circle" => new CircleRegionShapeDef { Position = point, Radius = (Fixed64)64 },
            _ => new PointRegionShapeDef { Position = point },
        };
    }

    private void AddRegionWithShape(RegionShapeDef shape)
    {
        var def = new RegionDef
        {
            Id = NextId("region", Document.Regions.Select(region => region.Id)),
            Shape = shape,
        };
        Document.Regions.Add(def);
        var item = new RegionItemViewModel(this, def);
        Regions.Add(item);
        RebuildRegionOptions();
        RefreshReferenceProperties();
        SelectedSection = TriggerPanelSection.Regions;
        SelectedRegion = item;
        OnPropertyChanged(nameof(RegionsSummary));
        Touch(regionsChanged: true);
    }

    [RelayCommand]
    public void RemoveRegion()
    {
        var item = SelectedRegion;
        if (item is null)
        {
            return;
        }

        var index = Regions.IndexOf(item);
        Document.Regions.Remove(item.Def);
        Regions.Remove(item);
        RebuildRegionOptions();
        RefreshReferenceProperties();
        SelectedRegion = Regions.Count == 0 ? null : Regions[Math.Min(index, Regions.Count - 1)];
        OnPropertyChanged(nameof(RegionsSummary));
        Touch(regionsChanged: true);
    }

    [RelayCommand]
    public void AddVariable()
    {
        var def = new VariableDef
        {
            Id = NextId("variable", Document.Variables.Select(variable => variable.Id)),
            InitialValue = TriggerValue.FromBool(false),
        };
        Document.Variables.Add(def);
        var item = new VariableItemViewModel(this, def);
        Variables.Add(item);
        RebuildVariableOptions();
        SelectedSection = TriggerPanelSection.Variables;
        SelectedVariable = item;
        OnPropertyChanged(nameof(VariablesSummary));
        Touch();
    }

    [RelayCommand]
    public void RemoveVariable()
    {
        var item = SelectedVariable;
        if (item is null)
        {
            return;
        }

        var index = Variables.IndexOf(item);
        Document.Variables.Remove(item.Def);
        Variables.Remove(item);
        RebuildVariableOptions();
        SelectedVariable = Variables.Count == 0 ? null : Variables[Math.Min(index, Variables.Count - 1)];
        OnPropertyChanged(nameof(VariablesSummary));
        Touch();
    }

    [RelayCommand]
    public void AddTrigger()
    {
        var def = new TriggerDef
        {
            Id = NextId("trigger", Document.Triggers.Select(trigger => trigger.Id)),
            Events = [new MapStartEventDef()],
        };
        Document.Triggers.Add(def);
        var item = new TriggerItemViewModel(this, def);
        Triggers.Add(item);
        RebuildTriggerOptions();
        RefreshReferenceProperties();
        SelectedSection = TriggerPanelSection.Triggers;
        SelectedTrigger = item;
        OnPropertyChanged(nameof(TriggersSummary));
        Touch();
    }

    [RelayCommand]
    public void RemoveTrigger()
    {
        var item = SelectedTrigger;
        if (item is null)
        {
            return;
        }

        var index = Triggers.IndexOf(item);
        Document.Triggers.Remove(item.Def);
        Triggers.Remove(item);
        RebuildTriggerOptions();
        RefreshReferenceProperties();
        SelectedTrigger = Triggers.Count == 0 ? null : Triggers[Math.Min(index, Triggers.Count - 1)];
        OnPropertyChanged(nameof(TriggersSummary));
        Touch();
    }

    public void OnRegionRenamed(RegionItemViewModel item, string oldId, string newId)
    {
        if (!string.IsNullOrEmpty(oldId))
        {
            RenameReferences(MapReferenceKind.Region, oldId, newId);
            RenameReferences(MapReferenceKind.PointRegion, oldId, newId);
        }

        RebuildRegionOptions();
        RefreshReferenceProperties();
        if (ReferenceEquals(item, SelectedRegion))
        {
            OnPropertyChanged(nameof(SelectedRegionId));
        }

        item.RefreshLocalization();
        Touch(regionsChanged: true);
    }

    public void OnRegionShapeChanged(RegionItemViewModel item)
    {
        RebuildRegionOptions();
        RefreshReferenceProperties();
        item.RefreshLocalization();
        Touch(regionsChanged: true);
    }

    public void OnRegionGeometryChanged(RegionItemViewModel item)
    {
        item.RefreshLocalization();
        Touch(regionsChanged: true);
    }

    public void OnVariableRenamed(VariableItemViewModel item, string oldId, string newId)
    {
        if (!string.IsNullOrEmpty(oldId))
        {
            foreach (var trigger in Triggers)
            {
                foreach (var condition in trigger.Conditions)
                {
                    if (condition.Variable == oldId)
                    {
                        condition.SetVariableFromRename(newId);
                    }
                }

                foreach (var action in trigger.Actions)
                {
                    if (action.IsSetVariable && action.Variable == oldId)
                    {
                        action.SetVariableFromRename(newId);
                    }
                }
            }
        }

        RebuildVariableOptions();
        item.RefreshLocalization();
        Touch();
    }

    public void OnVariableChanged(VariableItemViewModel item)
    {
        foreach (var trigger in Triggers)
        {
            foreach (var condition in trigger.Conditions)
            {
                condition.RefreshValueKind();
            }

            foreach (var action in trigger.Actions)
            {
                action.RefreshValueKind();
            }
        }

        item.RefreshLocalization();
        Touch();
    }

    public void OnTriggerRenamed(TriggerItemViewModel item, string oldId, string newId)
    {
        if (!string.IsNullOrEmpty(oldId))
        {
            RenameReferences(MapReferenceKind.Trigger, oldId, newId);
        }

        RebuildTriggerOptions();
        RefreshReferenceProperties();
        item.RefreshLocalization();
        Touch();
    }

    public void OnRowEdited() => Touch();

    public void Touch(bool regionsChanged = false)
    {
        _owner.ReportEdited();
        if (regionsChanged)
        {
            _owner.NotifyRegionsChanged();
        }

        Validate();
    }

    partial void OnSelectedRegionChanged(RegionItemViewModel? value)
    {
        OnPropertyChanged(nameof(HasSelectedRegion));
        OnPropertyChanged(nameof(SelectedRegionId));
        _owner.NotifyRegionsChanged();
    }

    partial void OnSelectedVariableChanged(VariableItemViewModel? value)
    {
        OnPropertyChanged(nameof(HasSelectedVariable));
    }

    partial void OnSelectedTriggerChanged(TriggerItemViewModel? value)
    {
        OnPropertyChanged(nameof(HasSelectedTrigger));
    }

    partial void OnSelectedSectionChanged(TriggerPanelSection value)
    {
        OnPropertyChanged(nameof(IsRegionsSection));
        OnPropertyChanged(nameof(IsVariablesSection));
        OnPropertyChanged(nameof(IsTriggersSection));
        if (value != TriggerPanelSection.Regions && IsPlacingRegion)
        {
            CancelRegionPlacement();
        }
    }

    private static string NextId(string prefix, IEnumerable<string> existing)
    {
        var used = new HashSet<string>(existing, StringComparer.Ordinal);
        for (var index = 1; ; index++)
        {
            var candidate = prefix + index.ToString(CultureInfo.InvariantCulture);
            if (!used.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private void RebuildRegionOptions()
    {
        Sync(RegionIds, Document.Regions.Select(region => region.Id));
        Sync(PointRegionIds, Document.Regions
            .Where(region => region.Shape is PointRegionShapeDef)
            .Select(region => region.Id));
    }

    private void RebuildVariableOptions()
    {
        Sync(VariableIds, Document.Variables.Select(variable => variable.Id));
    }

    private void RebuildTriggerOptions()
    {
        Sync(TriggerIds, Document.Triggers.Select(trigger => trigger.Id));
    }

    private void RenameReferences(MapReferenceKind kind, string oldId, string newId)
    {
        foreach (var property in AllReferenceProperties())
        {
            property.RenameReference(kind, oldId, newId);
        }
    }

    private void RefreshReferenceProperties()
    {
        foreach (var property in AllReferenceProperties())
        {
            property.RefreshReferenceOptions();
        }
    }

    private IEnumerable<DefPropertyViewModel> AllReferenceProperties()
    {
        foreach (var trigger in Triggers)
        {
            foreach (var context in trigger.Events)
            {
                foreach (var property in context.Properties)
                {
                    yield return property;
                }
            }

            foreach (var condition in trigger.Conditions)
            {
                foreach (var property in condition.Properties)
                {
                    yield return property;
                }
            }

            foreach (var action in trigger.Actions)
            {
                foreach (var property in action.Properties)
                {
                    yield return property;
                }
            }
        }
    }

    private static IReadOnlyList<string> ListEntityReferences()
    {
        var definitions = ContentStore.All<EntityDef>()
            .OrderBy(definition => definition.FullId, StringComparer.Ordinal)
            .ToList();
        var counts = definitions
            .GroupBy(definition => definition.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        return definitions
            .Select(definition => counts[definition.Id] == 1 ? definition.Id : definition.FullId)
            .ToList();
    }

    private void RebuildLabels()
    {
        Sync(RegionShapeLabels,
        [
            LocalizationService.Get("Trigger.Shape.Point"),
            LocalizationService.Get("Trigger.Shape.Rect"),
            LocalizationService.Get("Trigger.Shape.Circle"),
        ]);
        Sync(VariableTypeLabels,
        [
            LocalizationService.Get("Trigger.Type.Bool"),
            LocalizationService.Get("Trigger.Type.Integer"),
        ]);
        Sync(OperatorLabels, ["==", "!=", ">", ">=", "<", "<="]);
        Sync(ModeLabels,
        [
            LocalizationService.Get("Trigger.Mode.Repeatable"),
            LocalizationService.Get("Trigger.Mode.Once"),
        ]);
    }

    private static void Sync(ObservableCollection<string> target, IEnumerable<string> source)
    {
        var values = source as IReadOnlyList<string> ?? source.ToList();
        for (var index = 0; index < values.Count; index++)
        {
            if (index < target.Count)
            {
                if (target[index] != values[index])
                {
                    target[index] = values[index];
                }
            }
            else
            {
                target.Add(values[index]);
            }
        }

        while (target.Count > values.Count)
        {
            target.RemoveAt(target.Count - 1);
        }
    }
}
