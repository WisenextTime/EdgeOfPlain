using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.ViewModels.Triggers;

/// <summary>One trigger variable and its initial value.</summary>
public sealed class VariableItemViewModel(TriggerLayerViewModel layer, VariableDef def) : TriggerEditorItemViewModel(layer)
{
    public VariableDef Def { get; } = def;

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
            OnPropertyChanged();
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
