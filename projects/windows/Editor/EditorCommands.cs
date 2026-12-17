using System.Text.Json;
using ControlDeck.Deck;
using ControlDeck.Networking;
using ControlDeck.Localization;

namespace ControlDeck.Editor;

public sealed partial class EditorViewModel
{
    internal object Snapshot() => new
    {
        needsDiscord = page.Keys.Any(k => k.Action is "discord.mute" or "discord.deafen" or
            "discord.voiceChannel" or "discord.textChannel" or "discord.voiceMode" or "discord.leave"),
        parentId = folderHistory.FirstOrDefault(id => profile.Pages.Any(p => p.Id == id))
            ?? profile.Pages.First(p => !p.IsFolder).Id,
        folderIds = profile.Pages.Where(p => p.IsFolder).Select(p => p.Id),
        infoSlots = Tiles.Where(t => page.Keys[t.Index].Action == "spotify.info").Select(t => t.Index),
        songSlots = Tiles.Where(t => page.Keys[t.Index].Action is "spotify.play" or "spotify.info").Select(t => t.Index),
        folderSlots = Tiles.Where(t => page.Keys[t.Index].Action == NavigationActions.Folder).Select(t => t.Index),
        discordChannel = page.Keys[index].Action is "discord.textChannel" or "discord.voiceChannel",
        Profiles, Pages, profileId = profile.Id, pageId = page.Id, Screens, SelectedScreen,
        page.Columns, page.TilesPerScreen, tileCount = page.Keys.Length, maxTiles = DeckServer.MaxTileCount,
        TileCountLabel, Tiles, index, KeyTitle, Label, icon = SelectedIcon?.Id ?? (SelectedIcon == null ? "custom" : ""),
        IconSize, IconColor, color = ThemeColors.Hex(KeyColor), Argument, ArgumentHint, HasArgument, Multiline, HasObsOptions,
        CanBrowseFile, CanBrowseFolder, CanClear, CanApply, CanOpenFolder, NavigationTargets, HasNavigationTarget,
        NavigationTargetLabel, EditStatus, canDeletePage = page.IsFolder || profile.Pages.Count(p => !p.IsFolder) > 1
    };

    private static bool CanRun(DeckKey key) => ActionCatalog.Find(key.Action) is { Category: not "navigation" };

    private async Task TileCommand(string command, int slot, DeckServer server)
    {
        SelectKey(slot);
        if (index != slot) return;
        if (command == "deleteTile") { await Clear(); return; }
        if (!SaveDraft()) return;
        var key = page.Keys[slot];
        if (command == "duplicateTile")
        {
            if (key == new DeckKey() || Tiles.FirstOrDefault(tile => !tile.HasContent) is not { } target) return;
            if (UpdateKeys(keys => keys[target.Index] = key)) SelectKey(target.Index);
            return;
        }
        if (!CanRun(key)) throw new LocalizedError("error.unavailable");
        EditStatus = await server.RunLocal(key);
    }

    internal async Task Handle(string? command, JsonElement request, DeckServer server)
    {
        string Value() => request.GetProperty("value").GetString() ?? throw new InvalidDataException();
        int Slot(string field) => Tiles.First(tile => tile.Index == request.GetProperty(field).GetInt32()).Index;
        switch (command)
        {
            case "runTile" or "deleteTile" or "duplicateTile" when Value() == page.Id:
                await TileCommand(command, Slot("slot"), server);
                break;
            case "select": SelectKey(Slot("slot")); break;
            case "move": Move(Slot("from"), Slot("slot")); break;
            case "assign": await Assign(Slot("slot"), ActionCatalog.Find(Value()) ?? throw new InvalidDataException()); break;
            case "profile": SelectedProfile = Profiles.First(p => p.Id == Value()); break;
            case "page": SelectedPage = Pages.First(p => p.Id == Value()); break;
            case "screen" when request.GetProperty("value").GetInt32() is var screen && Screens.Contains(screen + 1):
                SelectedScreen = screen;
                break;
            case "label" when Value().Length <= 40: Label = Value(); break;
            case "argument" when HasArgument && Value().Length <= 2048: Argument = Value(); break;
            case "target" when HasNavigationTarget: SelectedNavigationTarget = NavigationTargets.First(t => t.Id == Value()); break;
            case "color" when ThemeColors.TryHex(Value(), out var color): KeyColor = color; break;
            case "iconSize" when request.GetProperty("value").GetInt32() is int size and >= 60 and <= 160:
                IconSize = size;
                MarkDirty();
                break;
            case "iconColor" when Value() == "" || ThemeColors.TryHex(Value(), out _):
                IconColor = Value() == "" ? null : Value();
                MarkDirty();
                break;
            case "icon": SelectedIcon = Icons.First(i => (i.Id ?? "") == Value()); break;
            case "createProfile": await CreateProfile(); break;
            case "renameProfile": await RenameProfile(); break;
            case "deleteProfile": await DeleteProfile(); break;
            case "createPage": await CreatePage(); break;
            case "renamePage": await RenamePage(); break;
            case "deletePage": await DeletePage(); break;
            case "resize":
                var layout = request.GetProperty("value");
                if (layout.GetProperty("pageId").GetString() != page.Id) throw new InvalidDataException();
                if (layout.TryGetProperty("total", out var total))
                    await ResizePage(total.GetInt32(), page.TilesPerScreen, page.Columns);
                else
                    await ResizePage(page.Keys.Length, layout.GetProperty("capacity").GetInt32(),
                        layout.GetProperty("columns").GetInt32());
                break;
            case "commit": SaveDraft(); break;
            case "clear": await Clear(); break;
            case "import": await ImportImage(); break;
            case "file" when CanBrowseFile: await BrowseFile(); break;
            case "folder" when CanBrowseFolder: await BrowseFolder(); break;
            case "open" when Value() == page.Id:
                var slot = Slot("slot");
                SelectKey(slot);
                if (index == slot && CanOpenFolder) OpenFolder();
                break;
            case "obs" when HasObsOptions: await ConfigureObs(); break;
            default: throw new InvalidDataException();
        }
        if (command is "target" or "icon" or "import" or "file" or "folder") SaveDraft();
    }
}
