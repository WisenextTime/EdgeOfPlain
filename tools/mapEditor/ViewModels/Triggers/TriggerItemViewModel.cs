using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using CommunityToolkit.Mvvm.Input;
using EdgeOfPlain.Content.Base.Triggers.Actions;
using EdgeOfPlain.Content.Base.Triggers.Conditions;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.ViewModels.Triggers;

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

        InitializeMapReferences(def);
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
            if (def is not null)
            {
                InitializeMapReferences(def);
            }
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
        else
        {
            def = CreateDef<TriggerActionDef>(type);
            if (def is not null)
            {
                InitializeMapReferences(def);
            }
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

    private void InitializeMapReferences(object def)
    {
        foreach (var property in def.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || !property.CanWrite || property.PropertyType != typeof(string))
            {
                continue;
            }

            if (property.GetCustomAttribute<MapReferenceAttribute>() is not { } reference)
            {
                continue;
            }

            if (property.GetValue(def) is string current && !string.IsNullOrEmpty(current))
            {
                continue;
            }

            var options = Layer.GetReferenceOptions(reference.Kind);
            var fallback = reference.Kind == MapReferenceKind.Trigger
                ? options.FirstOrDefault(id => !string.Equals(id, Def.Id, StringComparison.Ordinal))
                : options.FirstOrDefault();

            if (!string.IsNullOrEmpty(fallback))
            {
                property.SetValue(def, fallback);
            }
        }
    }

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
