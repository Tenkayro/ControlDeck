using System.Diagnostics;
using Windows.UI;
using CommunityToolkit.Mvvm.ComponentModel;
using ControlDeck.Deck;
using ControlDeck.Integrations.Obs;
using ControlDeck.Localization;
using ControlDeck.Networking;

namespace ControlDeck.Editor;

public sealed record DeckChoice(string Id, string Name);
public sealed record IconChoice(string? Id, string Name);
public sealed record TileViewModel(int Index, string Label, string Name, string? Symbol, string? Image,
    string? Background, string? Foreground, bool Selected, bool HasContent, bool CanRun, int IconSize, string? IconColor);

internal interface IEditorDialogs
{
    Task<string?> Name(string title, string initial);
    Task<bool> Confirm(string title, string message);
    Task<string?> PickImage();
    Task<string?> PickPath(bool folder, bool executable);
    Task<string?> ConfigureObs(string action, string argument);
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
    [ObservableProperty] public partial TileViewModel[] Tiles { get; set; }
    [ObservableProperty] public partial string TileCountLabel { get; set; } = "";
    [ObservableProperty] public partial int[] Screens { get; set; } = [];
    [ObservableProperty] public partial int SelectedScreen { get; set; } = -1;
    [ObservableProperty] public partial string KeyTitle { get; set; }
    [ObservableProperty] public partial string Label { get; set; }
    [ObservableProperty] public partial IconChoice? SelectedIcon { get; set; }
    internal int IconSize { get; private set; }
    internal string? IconColor { get; private set; }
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
    [ObservableProperty] public partial string EditStatus { get; set; }
    [ObservableProperty] public partial bool ServerReady { get; set; }
    [ObservableProperty] public partial string ServerStatus { get; set; }

    public IReadOnlyList<IconChoice> Icons { get; } =
    [
        new(null, Strings.Get("deck.iconAutomatic")),
        .. ActionCatalog.Symbols.Select(id => new IconChoice(id, Strings.Get("icon." + id)))
    ];

    internal EditorViewModel(LocalStore store, IEditorDialogs dialogs)
    {
        Profiles = [];
        Pages = [];
        Tiles = [];
        KeyTitle = "";
        Label = "";
        KeyColor = ThemeColors.KeyColor(null);
        Argument = "";
        ArgumentHint = "";
        EditStatus = "";
        ServerStatus = Strings.Get("devices.serverStarting");
        this.store = store;
        this.dialogs = dialogs;
        Navigate();
    }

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
        MarkDirty();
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
        index = newValue * page.TilesPerScreen;
        RefreshTiles();
        LoadDraft();
    }

    private void RestoreSelection(Action set)
    {
        loading = true;
        set();
        loading = false;
    }

    private readonly Stack<string> folderHistory = new();

    private void Navigate(string? profileId = null, string? pageId = null)
    {
        loading = true;
        var all = store.Data.Profiles;
        var previousPage = page?.Id;
        profile = Array.Find(all, item => item.Id == profileId) ?? all[0];
        page = Array.Find(profile.Pages, item => item.Id == pageId) ?? profile.Pages.First(item => !item.IsFolder);
        if (!page.IsFolder) folderHistory.Clear();
        else if (previousPage != page.Id && previousPage != null)
        {
            if (folderHistory.Contains(page.Id))
            {
                while (folderHistory.Pop() != page.Id) { }
            }
            else if (profile.Pages.Any(p => p.Id == previousPage)) folderHistory.Push(previousPage);
        }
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
        TileCountLabel = Strings.Format("deck.tileCountValue", page.Keys.Length, page.TilesPerScreen);
    }

    private void RefreshTiles()
    {
        var screen = index / page.TilesPerScreen;
        RestoreSelection(() => SelectedScreen = screen);
        var start = screen * page.TilesPerScreen;
        Tiles = page.Keys.Skip(start).Take(page.TilesPerScreen)
            .Select((key, position) => CreateTile(start + position, key)).ToArray();
    }

    private TileViewModel CreateTile(int slot, DeckKey key)
    {
        var title = ActionCatalog.Label(key, key.Action == NavigationActions.Folder
            ? NavigationActions.FindFolder(profile, key.Argument)?.DisplayName : null);
        var custom = key != new DeckKey();
        var color = ThemeColors.KeyColor(key.Color);
        var hasColor = color != ThemeColors.KeyColor(null);
        return new(slot, title, Strings.Format("deck.keyDescription", slot + 1,
            title.Length == 0 ? Strings.Get("deck.empty") : title), ActionCatalog.IconId(key), key.Image,
            hasColor ? ThemeColors.Hex(color) : null,
            hasColor ? ThemeColors.UseDarkForeground(color) ? "black" : "white" : null, slot == index, custom, CanRun(key), key.IconSize, key.IconColor);
    }

    private bool IsTile(int slot) => slot >= 0 && slot < page.Keys.Length;

    private void LoadDraft()
    {
        loading = true;
        EditStatus = "";
        var key = page.Keys[index];
        var definition = ActionCatalog.Find(key.Action);
        KeyTitle = definition?.Name ?? (key.Action.StartsWith("discord.", StringComparison.Ordinal)
            ? Strings.Get("discord.retired") : Strings.Format("deck.key", index + 1));
        Label = key.Label;
        IconSize = key.IconSize;
        IconColor = key.IconColor;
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

    private void MarkDirty(bool preview = true)
    {
        if (loading) return;
        CanApply = dirty = true;
        if (!preview) return;
        var position = index % page.TilesPerScreen;
        Tiles[position] = CreateTile(index, DraftKey());
    }

    internal void SelectKey(int slot)
    {
        if (!IsTile(slot) || index == slot || !SaveDraft()) return;
        index = slot;
        RefreshTiles();
        LoadDraft();
    }

    private void Apply()
    {
        if (SaveDraft()) LoadDraft();
    }

    internal bool IsDiscordVoiceChannel => page.Keys[index].Action switch
    {
        "discord.voiceChannel" => true,
        "discord.textChannel" => false,
        _ => throw new InvalidDataException()
    };

    internal void SetDiscordChannel(string link, string label)
    {
        if (Label.Length == 0) Label = label.Length > 40 ? label[..40] : label;
        Argument = link;
        Apply();
    }

    private async Task ConfigureObs()
    {
        var action = page.Keys[index].Action;
        if (await dialogs.ConfigureObs(action, Argument) is not { } argument) return;
        Argument = argument;
        Apply();
    }

    private async Task Clear()
    {
        if (!await dialogs.Confirm(Strings.Get("deck.clear"), Strings.Format("deck.clearConfirm", index + 1))) return;
        if (UpdateKeys(keys => keys[index] = new DeckKey())) LoadDraft();
    }

    private async Task ImportImage()
    {
        try
        {
            if (await dialogs.PickImage() is not { } path) return;
            draftImage = await ControlDeck.Deck.DeckImages.Import(path);
            RestoreSelection(() => SelectedIcon = null);
            unmatchedIcon = null;
            MarkDirty();
        }
        catch (Exception error)
        {
            Debug.WriteLine(error);
            EditStatus = error is LocalizedError localized ? localized.Message : Strings.Get("error.image");
        }
    }

    private async Task BrowseFile()
    {
        if (await dialogs.PickPath(false, !CanBrowseFolder) is { } path) Argument = path;
    }

    private async Task BrowseFolder()
    {
        if (await dialogs.PickPath(true, false) is { } path) Argument = path;
    }

    internal bool SaveDraft()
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
        IconSize = IconSize, IconColor = IconColor,
        Argument = Argument.Trim(), Image = draftImage, Color = $"#{KeyColor.R:X2}{KeyColor.G:X2}{KeyColor.B:X2}"
    };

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

    private bool SaveKeys(DeckKey[] keys, DeckPage? addedPage = null, DeckPage? layout = null)
    {
        var updated = (layout ?? page) with { Keys = keys };
        var pages = profile.Pages.Select(item => item.Id == page.Id ? updated : item);
        if (addedPage is not null) pages = pages.Append(addedPage);
        var newProfile = profile with { Pages = pages.ToArray() };
        if (!SaveProfiles(store.Data.Profiles.Select(item => item.Id == profile.Id ? newProfile : item).ToArray()))
            return false;
        profile = newProfile;
        page = updated;
        return true;
    }

    private async Task ResizePage(int count, int capacity, int columns)
    {
        if (count < 1 || count > DeckServer.MaxTileCount || !DeckPage.ValidLayout(columns, capacity))
            throw new InvalidDataException();
        if (!SaveDraft()) return;
        var current = page.Keys.Length;
        var title = Strings.Get("deck.tileCount");
        if (count == current && capacity == page.TilesPerScreen && columns == page.Columns) return;
        var empty = new DeckKey();
        if (count < current && page.Keys.Skip(count).Any(key => key != empty) &&
            !await dialogs.Confirm(title, Strings.Get("deck.trimTilesConfirm"))) return;

        var keys = new DeckKey[count];
        Array.Copy(page.Keys, keys, Math.Min(count, current));
        if (count > current) Array.Fill(keys, empty, current, count - current);
        if (!SaveKeys(keys, layout: page with { Columns = columns, TilesPerScreen = capacity })) return;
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

    private Task CreateProfile() => EditCollection(true, "new");
    private Task RenameProfile() => EditCollection(true, "rename");
    private Task DeleteProfile() => EditCollection(true, "delete");
    private Task CreatePage() => EditCollection(false, "new");
    private Task RenamePage() => EditCollection(false, "rename");
    private Task DeletePage() => EditCollection(false, "delete");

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
}
