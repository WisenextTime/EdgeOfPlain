using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;
using FixedMathSharp;

namespace EdgeOfPlain.MapEditor.ViewModels.Triggers;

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

    public EditorSession Session => _owner.Session;

    public TriggerTypeCatalog Catalog => _owner.Catalog;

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
        MapReferenceKind.Variable => VariableIds,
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
        var issues = TriggerValidator.Validate(Session, Document);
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

    /// <summary>Refreshes catalog labels, reference pickers and validation after reloading content/mods.</summary>
    public void RefreshAfterReload()
    {
        RebuildRegionOptions();
        RebuildVariableOptions();
        RebuildTriggerOptions();
        RefreshReferenceProperties();
        RefreshLocalization();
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
        var shape = CreateRegionShape(shapeKind ?? "point", 0, 0);
        if (shape is not null)
        {
            AddRegionWithShape(shape);
        }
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
        if (shape is not null)
        {
            AddRegionWithShape(shape);
        }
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

    private static string NormalizeShapeKind(string? shapeKind)
        => string.IsNullOrWhiteSpace(shapeKind) ? "point" : shapeKind;

    private RegionShapeDef? CreateRegionShape(string shapeKind, double x, double y)
    {
        var point = new Vector2d(
            (Fixed64)Math.Round((decimal)x, 2),
            (Fixed64)Math.Round((decimal)y, 2));
        switch (shapeKind)
        {
            case "rect":
                return new RectRegionShapeDef
                {
                    Position = point - new Vector2d((Fixed64)32, (Fixed64)32),
                    Size = new Vector2d((Fixed64)64, (Fixed64)64),
                };
            case "circle":
                return new CircleRegionShapeDef { Position = point, Radius = (Fixed64)64 };
            case "point":
                return new PointRegionShapeDef { Position = point };
            default:
            {
                var option = Catalog.GetRegionShapes()
                    .FirstOrDefault(item => string.Equals(item.Discriminator, shapeKind, StringComparison.Ordinal));
                if (option is null)
                {
                    return null;
                }

                try
                {
                    return Activator.CreateInstance(option.Type) as RegionShapeDef;
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }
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
        RefreshReferenceProperties();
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
        RefreshReferenceProperties();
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
            RenameReferences(MapReferenceKind.Variable, oldId, newId);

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
        RefreshReferenceProperties();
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

    private IReadOnlyList<string> ListEntityReferences()
    {
        var definitions = Session.Content.Store.All<EntityDef>()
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
        Sync(RegionShapeLabels, Catalog.GetRegionShapes().Select(option => option.Label));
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
                target[index] = values[index];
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
