using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using EdgeOfPlain.Content.Base.Triggers.Actions;
using EdgeOfPlain.Content.Base.Triggers.Conditions;
using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.MapEditor.ViewModels.Triggers;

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

    public string Header => Layer.Catalog.EventLabel(Def.GetType());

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

    public string Header => Layer.Catalog.ConditionLabel(Def.GetType());

    public ObservableCollection<DefPropertyViewModel> Properties { get; } = [];

    public bool HasProperties => Properties.Count > 0;

    private VariableCompareConditionDef? Compare => Def as VariableCompareConditionDef;

    public string Variable
    {
        get => Compare?.Variable ?? string.Empty;
        set
        {
            if (Compare is not { } compare) return;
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

    public string Header => Layer.Catalog.ActionLabel(Def.GetType());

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
