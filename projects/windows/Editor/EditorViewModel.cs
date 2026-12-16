using System.Collections.ObjectModel;
using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Microsoft.UI.Xaml.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlDeck.Deck;
using ControlDeck.Integrations.Obs;
using ControlDeck.Localization;
using ControlDeck.Networking;
using FluentIcons.Common;

namespace ControlDeck.Editor;

public sealed record DeckChoice(string Id, string Name);
public sealed record IconChoice(string? Id, Symbol Symbol, string Name);
public sealed record ActionItem(ActionDefinition Definition, Symbol Symbol, IRelayCommand Assign)
{
    public string Name => Definition.Name;
}
public sealed record ActionGroup(string Name, Symbol Symbol, ActionItem[] Items, bool Expanded);
public sealed record TileViewModel(int Index, string PageId, string Label, string Name, Symbol Symbol, BitmapImage? Image,
    Brush? Background, Brush? Foreground, bool Selected, bool HasContent, IRelayCommand Select,
    IRelayCommand Left, IRelayCommand Right, IRelayCommand Up, IRelayCommand Down)
{
    public bool HasImage => Image is not null;
    public Visibility ShowSymbol => HasContent && !HasImage ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ShowImage => HasImage ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ShowSelection => Selected ? Visibility.Visible : Visibility.Collapsed;
}

internal interface IEditorDialogs
{
    Task<string?> Name(string title, string initial);
    Task<int?> TileCount(int current, int maximum);
    Task<bool> Confirm(string title, string message);
    Task<string?> PickImage();
    Task<string?> PickPath(bool folder, bool executable);
    Task<string?> ConfigureObs(string action, string argument);
    Task Settings();
    Task Devices();
}

public sealed partial class EditorViewModel : ObservableObject
{
    private readonly LocalStore store;
    private readonly IEditorDialogs dialogs;
    private DeckProfile profile = null!;
    private DeckPage page = null!;
    private int index;
    private bool loading = true;
    private bool dirty;
    private string? draftImage;
    private string? unmatchedIcon;

    [ObservableProperty] public partial DeckChoice[] Profiles { get; set; }
    [ObservableProperty] public partial DeckChoice[] Pages { get; set; }
    [ObservableProperty] public partial DeckChoice? SelectedProfile { get; set; }
    [ObservableProperty] public partial DeckChoice? SelectedPage { get; set; }
    [ObservableProperty] public partial ObservableCollection<TileViewModel> Tiles { get; set; }
    [ObservableProperty] public partial string TileCountLabel { get; set; } = "";
    [ObservableProperty] public partial int[] Screens { get; set; } = [];
    [ObservableProperty] public partial int SelectedScreen { get; set; } = -1;
    [ObservableProperty] public partial bool HasMultipleScreens { get; set; }
    [ObservableProperty] public partial ActionGroup[] Groups { get; set; }
    [ObservableProperty] public partial string Search { get; set; }
    [ObservableProperty] public partial string KeyTitle { get; set; }
    [ObservableProperty] public partial string Label { get; set; }
    [ObservableProperty] public partial IconChoice? SelectedIcon { get; set; }
    [ObservableProperty] public partial Color KeyColor { get; set; }
    [ObservableProperty] public partial string Argument { get; set; }
    [ObservableProperty] public partial string ArgumentHint { get; set; }
    [ObservableProperty] public partial bool HasArgument { get; set; }
    [ObservableProperty] public partial DeckChoice[] NavigationTargets { get; set; } = [];
    [ObservableProperty] public partial DeckChoice? SelectedNavigationTarget { get; set; }
    [ObservableProperty] public partial string NavigationTargetLabel { get; set; } = "";
    [ObservableProperty] public partial bool HasNavigationTarget { get; set; }
    [ObservableProperty] public partial bool CanOpenFolder { get; set; }
    [ObservableProperty] public partial bool HasObsOptions { get; set; }
    [ObservableProperty] public partial bool Multiline { get; set; }
    [ObservableProperty] public partial bool CanBrowseFile { get; set; }
    [ObservableProperty] public partial bool CanBrowseFolder { get; set; }
    [ObservableProperty] public partial bool CanClear { get; set; }
    [ObservableProperty] public partial bool CanApply { get; set; }
    [ObservableProperty] public partial bool HasNoActions { get; set; }
    [ObservableProperty] public partial string EditStatus { get; set; }
    [ObservableProperty] public partial bool ServerReady { get; set; }
    [ObservableProperty] public partial string ServerStatus { get; set; }

    public IReadOnlyList<IconChoice> Icons { get; } =
    [
        new(null, Symbol.ArrowClockwise, Strings.Get("deck.iconAutomatic")),
        .. ActionCatalog.Symbols.Select(id => new IconChoice(id, ParseSymbol(id), IconName(id)))
    ];

    internal EditorViewModel(LocalStore store, IEditorDialogs dialogs)
    {
        Profiles = [];
        Pages = [];
        Tiles = [];
        Groups = [];
        Search = "";
        KeyTitle = "";
        Label = "";
        KeyColor = ThemeColors.KeyColor(null);
        Argument = "";
        ArgumentHint = "";
        EditStatus = "";
        ServerStatus = Strings.Get("devices.serverStarting");
        this.store = store;
        this.dialogs = dialogs;
        BuildLibrary();
        Navigate();
    }

    partial void OnSearchChanged(string value) => BuildLibrary();
    partial void OnLabelChanged(string value) => MarkDirty();
    partial void OnKeyColorChanged(Color value) => MarkDirty();
    partial void OnArgumentChanged(string value) => MarkDirty(preview: false);

    partial void OnSelectedNavigationTargetChanged(DeckChoice? value)
    {
        if (loading || value is null) return;
        Argument = value.Id;
        CanOpenFolder = page.Keys[index].Action == NavigationActions.Folder;
    }

    partial void OnSelectedIconChanged(IconChoice? value)
    {
        if (loading) return;
        draftImage = null;
        unmatchedIcon = null;
        MarkDirty(imageChanged: true);
    }

    partial void OnSelectedProfileChanged(DeckChoice? oldValue, DeckChoice? newValue)
    {
        if (loading || newValue is null) return;
        if (!SaveDraft()) { RestoreSelection(() => SelectedProfile = oldValue); return; }
        index = 0;
        Navigate(newValue.Id);
    }

    partial void OnSelectedPageChanged(DeckChoice? oldValue, DeckChoice? newValue)
    {
        if (loading || newValue is null) return;
        if (!SaveDraft()) { RestoreSelection(() => SelectedPage = oldValue); return; }
        index = 0;
        Navigate(profile.Id, newValue.Id);
    }

    partial void OnSelectedScreenChanged(int oldValue, int newValue)
    {
        if (loading || newValue < 0 || newValue >= page.ScreenCount) return;
        if (!SaveDraft()) { RestoreSelection(() => SelectedScreen = oldValue); return; }
        index = newValue * DeckPage.TilesPerScreen;
        RefreshTiles();
        LoadDraft();
    }

    private void RestoreSelection(Action set)
    {
        loading = true;
        set();
        loading = false;
    }

    private void Navigate(string? profileId = null, string? pageId = null)
    {
        loading = true;
        var all = store.Data.Profiles;
        var previousPage = page?.Id;
        profile = Array.Find(all, item => item.Id == profileId) ?? all[0];
        page = Array.Find(profile.Pages, item => item.Id == pageId) ?? profile.Pages.First(item => !item.IsFolder);
        index = previousPage == page.Id ? Math.Min(index, page.Keys.Length - 1) : 0;
        Profiles = all.Select(item => new DeckChoice(item.Id, item.DisplayName)).ToArray();
        Pages = profile.Pages.Select(item => new DeckChoice(item.Id,
            item.IsFolder ? Strings.Format("nav.folderChoice", item.DisplayName) : item.DisplayName)).ToArray();
        SelectedProfile = Profiles.First(item => item.Id == profile.Id);
        SelectedPage = Pages.First(item => item.Id == page.Id);
        loading = false;
        RefreshLayout();
        RefreshTiles();
        LoadDraft();
    }

    private void RefreshLayout()
    {
        RestoreSelection(() =>
        {
            SelectedScreen = -1;
            Screens = Enumerable.Range(1, page.ScreenCount).ToArray();
        });
        HasMultipleScreens = page.ScreenCount > 1;
        TileCountLabel = Strings.Format("deck.tileCountValue", page.Keys.Length);
    }

    private void RefreshTiles()
    {
        var screen = index / DeckPage.TilesPerScreen;
        RestoreSelection(() => SelectedScreen = screen);
        var start = screen * DeckPage.TilesPerScreen;
        Tiles = new(page.Keys.Skip(start).Take(DeckPage.TilesPerScreen)
            .Select((key, position) => CreateTile(start + position, key, EditorImages.Read(key.Image))));
    }

    private TileViewModel CreateTile(int slot, DeckKey key, BitmapImage? image)
    {
        var title = ActionCatalog.Label(key, key.Action == NavigationActions.Folder
            ? NavigationActions.FindFolder(profile, key.Argument)?.DisplayName : null);
        var custom = key != new DeckKey();
        var color = ThemeColors.KeyColor(key.Color);
        var hasColor = color != ThemeColors.KeyColor(null);
        return new(slot, page.Id, title, Strings.Format("deck.keyDescription", slot + 1,
            title.Length == 0 ? Strings.Get("deck.empty") : title), ParseSymbol(ActionCatalog.IconId(key)), image,
            hasColor ? new SolidColorBrush(color) : null,
            hasColor ? new SolidColorBrush(ThemeColors.UseDarkForeground(color) ? Colors.Black : Colors.White) : null,
            slot == index, custom, new RelayCommand(() => SelectKey(slot)),
            MoveCommand(slot, slot % DeckPage.Columns > 0 ? slot - 1 : -1),
            MoveCommand(slot, slot % DeckPage.Columns < DeckPage.Columns - 1 ? slot + 1 : -1),
            MoveCommand(slot, slot - DeckPage.Columns), MoveCommand(slot, slot + DeckPage.Columns));
    }

    private IRelayCommand MoveCommand(int from, int to) => new RelayCommand(() => Move(from, to), () => IsTile(to));

    private bool IsTile(int slot) => slot >= 0 && slot < page.Keys.Length;

    private void LoadDraft()
    {
        loading = true;
        var key = page.Keys[index];
        var definition = ActionCatalog.Find(key.Action);
        KeyTitle = definition?.Name ?? Strings.Format("deck.key", index + 1);
        Label = key.Label;
        KeyColor = ThemeColors.KeyColor(key.Color);
        Argument = key.Argument;
        var icon = key.Icon.Length == 0 ? null : ActionCatalog.IconId(key);
        draftImage = key.Image;
        unmatchedIcon = key.Icon.Length > 0 && icon is null ? key.Icon : null;
        SelectedIcon = key.Image is null && unmatchedIcon is null ? Icons.FirstOrDefault(choice => choice.Id == icon) : null;
        ArgumentHint = definition?.ArgumentHint ?? "";
        HasObsOptions = ObsActionOptions.For(key.Action).Length > 0;
        HasArgument = definition?.HasArgument == true && !HasObsOptions;
        HasNavigationTarget = NavigationActions.HasTarget(key.Action);
        NavigationTargetLabel = key.Action switch
        {
            NavigationActions.Folder => Strings.Get("nav.targetFolder"),
            NavigationActions.Profile => Strings.Get("nav.targetProfile"),
            NavigationActions.GoTo => Strings.Get("nav.targetPage"),
            _ => ""
        };
        NavigationTargets = key.Action switch
        {
            NavigationActions.Folder => profile.Pages.Where(item => item.IsFolder && item.Id != page.Id)
                .Select(item => new DeckChoice(item.Id, item.DisplayName)).ToArray(),
            NavigationActions.Profile => Profiles,
            NavigationActions.GoTo => profile.Pages.Where(item => !item.IsFolder)
                .SelectMany(item => Enumerable.Range(0, item.ScreenCount)
                    .Select(screen => new DeckChoice(item.ScreenId(screen), item.ScreenName(screen)))).ToArray(),
            _ => []
        };
        SelectedNavigationTarget = NavigationTargets.FirstOrDefault(item => item.Id == key.Argument);
        CanOpenFolder = key.Action == NavigationActions.Folder &&
            NavigationActions.FindFolder(profile, key.Argument) is not null;
        Multiline = key.Action == "system.macro";
        CanBrowseFile = key.Action is "system.program" or "system.file";
        CanBrowseFolder = key.Action == "system.file";
        CanClear = key != new DeckKey();
        dirty = false;
        CanApply = false;
        loading = false;
    }

    private void MarkDirty(bool preview = true, bool imageChanged = false)
    {
        if (loading) return;
        CanApply = dirty = true;
        if (!preview) return;
        var position = index % DeckPage.TilesPerScreen;
        var image = imageChanged ? EditorImages.Read(draftImage) : Tiles[position].Image;
        Tiles[position] = CreateTile(index, DraftKey(), image);
    }

    private void SelectKey(int slot)
    {
        if (!IsTile(slot) || index == slot || !SaveDraft()) return;
        index = slot;
        RefreshTiles();
        LoadDraft();
    }

    [RelayCommand]
    private void Apply()
    {
        if (SaveDraft()) LoadDraft();
    }

    [RelayCommand]
    private async Task ConfigureObs()
    {
        var action = page.Keys[index].Action;
        if (await dialogs.ConfigureObs(action, Argument) is not { } argument) return;
        Argument = argument;
        Apply();
    }

    [RelayCommand]
    private void Clear()
    {
        if (UpdateKeys(keys => keys[index] = new DeckKey())) LoadDraft();
    }

    [RelayCommand]
    private async Task ImportImage()
    {
        try
        {
            if (await dialogs.PickImage() is not { } path) return;
            draftImage = await EditorImages.Import(path);
            RestoreSelection(() => SelectedIcon = null);
            unmatchedIcon = null;
            MarkDirty(imageChanged: true);
        }
        catch (Exception error)
        {
            Debug.WriteLine(error);
            EditStatus = error is LocalizedError localized ? localized.Message : Strings.Get("error.image");
        }
    }

    [RelayCommand]
    private async Task BrowseFile()
    {
        if (await dialogs.PickPath(false, !CanBrowseFolder) is { } path) Argument = path;
    }

    [RelayCommand]
    private async Task BrowseFolder()
    {
        if (await dialogs.PickPath(true, false) is { } path) Argument = path;
    }

    [RelayCommand]
    private Task OpenSettings() => dialogs.Settings();
    [RelayCommand]
    private Task OpenDevices() => dialogs.Devices();

    private bool SaveDraft()
    {
        if (!dirty) return true;
        var key = DraftKey();
        if (!UpdateKeys(keys => keys[index] = key)) return false;
        dirty = CanApply = false;
        CanClear = key != new DeckKey();
        return true;
    }

    private DeckKey DraftKey() => page.Keys[index] with
    {
        Label = Label.Trim(), Icon = SelectedIcon?.Id ?? unmatchedIcon ?? "",
        Argument = Argument.Trim(), Image = draftImage, Color = $"#{KeyColor.R:X2}{KeyColor.G:X2}{KeyColor.B:X2}"
    };

    [RelayCommand]
    private void OpenFolder()
    {
        if (NavigationActions.FindFolder(profile, Argument) is { } folder && SaveDraft())
            Navigate(profile.Id, folder.Id);
    }

    internal async Task Assign(int slot, ActionDefinition action)
    {
        if (!IsTile(slot) || !SaveDraft()) return;

        var key = page.Keys[slot];
        var argument = key.Action == action.Id ? key.Argument : "";
        DeckPage? folder = null;
        if (action.Id == NavigationActions.Folder && NavigationActions.FindFolder(profile, argument) is null)
        {
            var sourcePage = page.Id;
            if (await dialogs.Name(Strings.Get("nav.newFolder"), "") is not { } name ||
                page.Id != sourcePage || !IsTile(slot)) return;
            folder = DeckPage.Create(name) with { IsFolder = true };
            argument = folder.Id;
        }

        if (!UpdateKeys(keys => keys[slot] = keys[slot] with { Action = action.Id, Argument = argument }, folder)) return;
        index = slot;
        if (folder is not null)
        {
            Navigate(profile.Id, page.Id);
            return;
        }
        RefreshTiles();
        LoadDraft();
    }

    internal void Move(int from, int to)
    {
        if (!IsTile(from) || !IsTile(to) || from == to || !SaveDraft() ||
            !UpdateKeys(keys => (keys[from], keys[to]) = (keys[to], keys[from]))) return;
        index = to;
        RefreshTiles();
        LoadDraft();
    }

    private bool UpdateKeys(Action<DeckKey[]> edit, DeckPage? addedPage = null)
    {
        var keys = (DeckKey[])page.Keys.Clone();
        edit(keys);
        if (!SaveKeys(keys, addedPage)) return false;
        RefreshTiles();
        return true;
    }

    private bool SaveKeys(DeckKey[] keys, DeckPage? addedPage = null)
    {
        var updated = page with { Keys = keys };
        var pages = profile.Pages.Select(item => item.Id == page.Id ? updated : item);
        if (addedPage is not null) pages = pages.Append(addedPage);
        var newProfile = profile with { Pages = pages.ToArray() };
        if (!SaveProfiles(store.Data.Profiles.Select(item => item.Id == profile.Id ? newProfile : item).ToArray()))
            return false;
        profile = newProfile;
        page = updated;
        return true;
    }

    [RelayCommand]
    private async Task ResizePage()
    {
        if (!SaveDraft()) return;
        var current = page.Keys.Length;
        var title = Strings.Get("deck.tileCount");
        if (await dialogs.TileCount(current, DeckServer.MaxTileCount) is not { } count || count == current) return;
        var empty = new DeckKey();
        if (count < current && page.Keys.Skip(count).Any(key => key != empty) &&
            !await dialogs.Confirm(title, Strings.Get("deck.trimTilesConfirm"))) return;

        var keys = new DeckKey[count];
        Array.Copy(page.Keys, keys, Math.Min(count, current));
        if (count > current) Array.Fill(keys, empty, current, count - current);
        if (!SaveKeys(keys)) return;
        index = count > current ? current : Math.Min(index, count - 1);
        RefreshLayout();
        RefreshTiles();
        LoadDraft();
    }

    private bool SaveProfiles(DeckProfile[] values)
    {
        try
        {
            if (DeckServer.ConfigurationMessage(new(Guid.Empty.ToString("N"), values)).Length > DeckServer.MaxConfigurationBytes)
                throw new LocalizedError("error.deckSize");
            store.Update(data => data with { Profiles = values });
            EditStatus = "";
            return true;
        }
        catch (Exception error)
        {
            Debug.WriteLine(error);
            EditStatus = error is LocalizedError localized ? localized.Message : Strings.Get("error.saveDeck");
            return false;
        }
    }

    private void BuildLibrary()
    {
        var filter = Search.Trim();
        Groups = ActionCatalog.Items
            .Where(item => item.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
                Strings.Get($"categories.{item.Category}").Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .GroupBy(item => item.Category)
            .Select(group => new ActionGroup(Strings.Get($"categories.{group.Key}"), group.Key switch
            {
                "obs" => Symbol.Video,
                "discord" => Symbol.Chat,
                "audio" => Symbol.Speaker2,
                "navigation" => Symbol.FolderOpen,
                _ => Symbol.Window
            }, group.Select(item => new ActionItem(item, ParseSymbol(item.Icon), new AsyncRelayCommand(() => Assign(index, item)))).ToArray(),
                filter.Length > 0 || group.Key == "obs"))
            .ToArray();
        HasNoActions = Groups.Length == 0;
    }

    [RelayCommand] private Task CreateProfile() => EditCollection(true, "new");
    [RelayCommand] private Task RenameProfile() => EditCollection(true, "rename");
    [RelayCommand] private Task DeleteProfile() => EditCollection(true, "delete");
    [RelayCommand] private Task CreatePage() => EditCollection(false, "new");
    [RelayCommand] private Task RenamePage() => EditCollection(false, "rename");
    [RelayCommand] private Task DeletePage() => EditCollection(false, "delete");

    private async Task EditCollection(bool isProfile, string operation)
    {
        var all = store.Data.Profiles;
        if (operation == "delete" && (isProfile ? all.Length <= 1 :
            !page.IsFolder && profile.Pages.Count(item => !item.IsFolder) <= 1)) return;
        if (!SaveDraft()) return;
        all = store.Data.Profiles;
        var current = isProfile ? profile.DisplayName : page.DisplayName;
        var title = Strings.Get(isProfile ? "deck.profile" : "deck.page");
        string? name = null;
        if (operation == "delete")
        {
            if (!await dialogs.Confirm(title, Strings.Format("deck.removeConfirm", current))) return;
        }
        else
        {
            if (operation == "new") title = Strings.Get(isProfile ? "deck.newProfile" : "deck.newPage");
            name = await dialogs.Name(title, operation == "new" ? "" : current);
            if (name is null) return;
        }

        if (isProfile)
        {
            var updated = operation == "new" ? DeckProfile.Create(name) : profile with { Name = name ?? current, NameKey = null };
            var profiles = operation switch
            {
                "new" => [.. all, updated],
                "rename" => all.Select(item => item.Id == profile.Id ? updated : item).ToArray(),
                _ => all.Where(item => item.Id != profile.Id).ToArray()
            };
            if (SaveProfiles(profiles)) Navigate(updated.Id, page.Id);
        }
        else
        {
            var updated = operation == "new" ? DeckPage.Create(name) : page with { Name = name ?? current, NameKey = "" };
            var pages = operation switch
            {
                "new" => [.. profile.Pages, updated],
                "rename" => profile.Pages.Select(item => item.Id == page.Id ? updated : item).ToArray(),
                _ => profile.Pages.Where(item => item.Id != page.Id).ToArray()
            };
            if (SaveProfiles(all.Select(item => item.Id == profile.Id ? profile with { Pages = pages } : item).ToArray()))
                Navigate(profile.Id, updated.Id);
        }
    }

    private static Symbol ParseSymbol(string? value) => Enum.TryParse<Symbol>(value, out var symbol) ? symbol : Symbol.Grid;
    private static string IconName(string id) => Strings.Get("icon." + id);
}
