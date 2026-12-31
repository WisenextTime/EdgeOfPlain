using System;
using System.Collections.ObjectModel;
using System.Globalization;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.MapEditor.Services;
using FixedMathSharp;

namespace EdgeOfPlain.MapEditor.ViewModels.Triggers;

/// <summary>One named area (point, rect, circle, or mod-defined shape) in world units.</summary>
public sealed class RegionItemViewModel : TriggerEditorItemViewModel
{
    public RegionItemViewModel(TriggerLayerViewModel layer, RegionDef def)
        : base(layer)
    {
        Def = def;
        RebuildCustomShapeProperties();
    }

    public RegionDef Def { get; }

    public ObservableCollection<DefPropertyViewModel> CustomShapeProperties { get; } = [];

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
            Layer.OnRegionRenamed(this, old, value);
        }
    }

    public int ShapeIndex
    {
        get
        {
            var options = Layer.Catalog.GetRegionShapes();
            var currentType = Def.Shape.GetType();
            for (var index = 0; index < options.Count; index++)
            {
                if (options[index].Type == currentType)
                {
                    return index;
                }
            }

            return -1;
        }
        set
        {
            var options = Layer.Catalog.GetRegionShapes();
            if (value < 0 || value >= options.Count || value == ShapeIndex)
            {
                return;
            }

            var targetType = options[value].Type;
            var position = Position;
            RegionShapeDef? next = targetType == typeof(PointRegionShapeDef)
                ? new PointRegionShapeDef { Position = position }
                : targetType == typeof(RectRegionShapeDef)
                    ? new RectRegionShapeDef { Position = position, Size = new Vector2d((Fixed64)64, (Fixed64)64) }
                    : targetType == typeof(CircleRegionShapeDef)
                        ? new CircleRegionShapeDef { Position = position, Radius = (Fixed64)64 }
                        : Activator.CreateInstance(targetType) as RegionShapeDef;

            if (next is null)
            {
                return;
            }

            Def.Shape = next;
            RebuildCustomShapeProperties();

            OnPropertyChanged();
            OnPropertyChanged(nameof(IsPoint));
            OnPropertyChanged(nameof(IsRect));
            OnPropertyChanged(nameof(IsCircle));
            OnPropertyChanged(nameof(IsBuiltInShape));
            OnPropertyChanged(nameof(IsCustomShape));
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

    public bool IsPoint => Def.Shape is PointRegionShapeDef;

    public bool IsRect => Def.Shape is RectRegionShapeDef;

    public bool IsCircle => Def.Shape is CircleRegionShapeDef;

    public bool IsBuiltInShape => IsPoint || IsRect || IsCircle;

    public bool IsCustomShape => !IsBuiltInShape;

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
        _ => Layer.Catalog.ShapeLabel(Def.Shape.GetType()),
    };

    public override void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Display));
        OnPropertyChanged(nameof(Detail));
        foreach (var property in CustomShapeProperties)
        {
            property.RefreshLocalization();
        }
    }

    private void RebuildCustomShapeProperties()
    {
        CustomShapeProperties.Clear();
        if (IsCustomShape)
        {
            foreach (var property in DefPropertyViewModel.ForTarget(
                Def.Shape,
                () => Layer.OnRegionGeometryChanged(this),
                Layer.GetReferenceOptions))
            {
                CustomShapeProperties.Add(property);
            }
        }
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
