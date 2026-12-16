using System.Globalization;
using ControlDeck.Deck;
using ControlDeck.Localization;
using Newtonsoft.Json.Linq;

namespace ControlDeck.Integrations.Obs;

internal sealed class ObsActions(Func<string, JObject?, JObject> send)
{
    internal void Execute(DeckKey key)
    {
        var fields = ObsActionOptions.Required(key.Action, key.Argument);
        string Field(string name) => fields[name];
        switch (key.Action)
        {
            case "obs.record": Request("ToggleRecord"); break;
            case "obs.recordPause": Request("ToggleRecordPause"); break;
            case "obs.chapter":
                Request("CreateRecordChapter", Field("chapter") is { Length: > 0 } chapter ? Data("chapterName", chapter) : null);
                break;
            case "obs.stream": Request("ToggleStream"); break;
            case "obs.virtualCam": Request("ToggleVirtualCam"); break;
            case "obs.replay": Request("ToggleReplayBuffer"); break;
            case "obs.replaySave": Request("SaveReplayBuffer"); break;
            case "obs.collection": Request("SetCurrentSceneCollection", Data("sceneCollectionName", Field("collection"))); break;
            case "obs.profile": Request("SetCurrentProfile", Data("profileName", Field("profile"))); break;
            case "obs.scene":
                Request(Field("mode") == "preview" ? "SetCurrentPreviewScene" : "SetCurrentProgramScene", Data("sceneName", Field("scene")));
                break;
            case "obs.source":
                var sceneItem = SceneItem(Field("scene"), Field("source"));
                sceneItem["sceneItemEnabled"] = !Flag("GetSceneItemEnabled", "sceneItemEnabled", sceneItem);
                Request("SetSceneItemEnabled", sceneItem);
                break;
            case "obs.mute":
                var input = Data("inputName", Field("input"));
                if (Field("mode") == "toggle") Request("ToggleInputMute", input);
                else { input["inputMuted"] = Field("mode") == "mute"; Request("SetInputMute", input); }
                break;
            case "obs.volume":
                SetVolume(Field("input"), Field("mode"), int.Parse(Field("volume"), CultureInfo.InvariantCulture));
                break;
            case "obs.media":
                var media = Data("inputName", Field("input"));
                var mode = Field("mode");
                if (mode == "playPause") mode = IsPlaying(media) ? "pause" : "play";
                media["mediaAction"] = "OBS_WEBSOCKET_MEDIA_INPUT_ACTION_" + mode.ToUpperInvariant();
                Request("TriggerMediaInputAction", media);
                break;
            case "obs.studio":
                Request("SetStudioModeEnabled", Data("studioModeEnabled", !Flag("GetStudioModeEnabled", "studioModeEnabled")));
                break;
            case "obs.transition":
                Request("SetCurrentSceneTransition", Data("transitionName", Field("transition")));
                if (Duration(Field("duration")) is { } duration)
                    Request("SetCurrentSceneTransitionDuration", Data("transitionDuration", duration));
                break;
            case "obs.filter":
                var filter = Filter(Field("source"), Field("filter"));
                filter["filterEnabled"] = !Flag("GetSourceFilter", "filterEnabled", filter);
                Request("SetSourceFilterEnabled", filter);
                break;
            case "obs.screenshot": SaveScreenshot(Field("source")); break;
            case "obs.take": Request("TriggerStudioModeTransition"); break;
            case "obs.sceneTransition":
                var transition = Data("sceneName", Field("scene"));
                transition["transitionName"] = Field("transition") is { Length: > 0 } name ? name : JValue.CreateNull();
                transition["transitionDuration"] = Duration(Field("duration")) is { } length ? length : JValue.CreateNull();
                Request("SetSceneSceneTransitionOverride", transition);
                break;
            default: throw new LocalizedError("error.unavailable");
        }
    }

    internal string? Read(DeckKey key)
    {
        var fields = ObsActionOptions.Required(key.Action, key.Argument);
        string Field(string name) => fields[name];
        return key.Action switch
        {
            "obs.record" => State(Flag("GetRecordStatus", "outputActive")),
            "obs.recordPause" => Flag("GetRecordStatus", "outputActive") ? State(Flag("GetRecordStatus", "outputPaused")) : "unavailable",
            "obs.chapter" => Flag("GetRecordStatus", "outputActive") ? null : "unavailable",
            "obs.stream" => State(Flag("GetStreamStatus", "outputActive")),
            "obs.virtualCam" => State(Flag("GetVirtualCamStatus", "outputActive")),
            "obs.replay" => State(Flag("GetReplayBufferStatus", "outputActive")),
            "obs.replaySave" => Flag("GetReplayBufferStatus", "outputActive") ? null : "unavailable",
            "obs.collection" => State(Request("GetSceneCollectionList").Value<string>("currentSceneCollectionName") == Field("collection")),
            "obs.profile" => State(Request("GetProfileList").Value<string>("currentProfileName") == Field("profile")),
            "obs.scene" => ReadScene(Field("mode"), Field("scene")),
            "obs.source" => State(Flag("GetSceneItemEnabled", "sceneItemEnabled", SceneItem(Field("scene"), Field("source")))),
            "obs.mute" => State(Flag("GetInputMute", "inputMuted", Data("inputName", Field("input")))),
            "obs.volume" => Math.Round(Request("GetInputVolume", Data("inputName", Field("input"))).Value<double>("inputVolumeMul") * 100)
                .ToString(CultureInfo.InvariantCulture),
            "obs.media" when Field("mode") is "playPause" or "play" or "pause" => State(IsPlaying(Data("inputName", Field("input")))),
            "obs.studio" => State(Flag("GetStudioModeEnabled", "studioModeEnabled")),
            "obs.transition" => State(Request("GetSceneTransitionList").Value<string>("currentSceneTransitionName") == Field("transition")),
            "obs.filter" => State(Flag("GetSourceFilter", "filterEnabled", Filter(Field("source"), Field("filter")))),
            "obs.take" => Flag("GetStudioModeEnabled", "studioModeEnabled") ? null : "unavailable",
            "obs.sceneTransition" => ReadSceneTransition(Field("scene"), Field("transition"), Field("duration")),
            _ => null
        };
    }

    internal string[] Choices(string action, string field, string dependency)
    {
        IEnumerable<string?> names = field switch
        {
            "scene" when action == "obs.source" => SceneNames().Concat(Names("GetGroupList", "groups")),
            "scene" => SceneNames(),
            "input" => Names("GetInputList", "inputs", "inputName"),
            "source" when action == "obs.source" && dependency.Length > 0 =>
                Names(Names("GetGroupList", "groups").Contains(dependency) ? "GetGroupSceneItemList" : "GetSceneItemList",
                    "sceneItems", "sourceName", Data("sceneName", dependency)),
            "source" => SceneNames().Concat(Names("GetInputList", "inputs", "inputName")),
            "filter" when dependency.Length > 0 => Names("GetSourceFilterList", "filters", "filterName", Data("sourceName", dependency)),
            "transition" => Names("GetSceneTransitionList", "transitions", "transitionName"),
            "profile" => Names("GetProfileList", "profiles"),
            "collection" => Names("GetSceneCollectionList", "sceneCollections"),
            _ => []
        };
        return names.OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private IEnumerable<string?> SceneNames() => Names("GetSceneList", "scenes", "sceneName");

    private IEnumerable<string?> Names(string request, string list, string? property = null, JObject? data = null) =>
        Request(request, data)[list]?.Select(entry => property is null ? entry.Value<string>() : entry.Value<string>(property)) ?? [];

    private void SetVolume(string name, string mode, int percent)
    {
        var data = Data("inputName", name);
        var amount = percent / 100d;
        if (mode != "set")
        {
            var volume = Request("GetInputVolume", data).Value<double>("inputVolumeMul");
            amount = Math.Clamp(volume + (mode == "increase" ? amount : -amount), 0, 20);
        }
        data["inputVolumeMul"] = amount;
        Request("SetInputVolume", data);
    }

    private void SaveScreenshot(string source)
    {
        if (source.Length == 0)
            source = Request("GetCurrentProgramScene").Value<string>("currentProgramSceneName") ?? throw new LocalizedError("error.obsName");
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (pictures.Length == 0) pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
        var directory = Path.Combine(pictures, "ControlDeck");
        Directory.CreateDirectory(directory);
        var name = $"OBS-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}-{Guid.NewGuid():N}.png";
        Request("SaveSourceScreenshot", new JObject
        {
            ["sourceName"] = source, ["imageFormat"] = "png", ["imageFilePath"] = Path.Combine(directory, name)
        });
    }

    private string ReadScene(string mode, string scene)
    {
        if (mode == "preview" && !Flag("GetStudioModeEnabled", "studioModeEnabled")) return "unavailable";
        var property = mode == "preview" ? "currentPreviewSceneName" : "currentProgramSceneName";
        return State(Request("GetSceneList").Value<string>(property) == scene);
    }

    private string ReadSceneTransition(string scene, string transition, string duration)
    {
        var result = Request("GetSceneSceneTransitionOverride", Data("sceneName", scene));
        return State((result.Value<string>("transitionName") ?? "") == transition &&
            result.Value<int?>("transitionDuration") == Duration(duration));
    }

    private JObject SceneItem(string scene, string source)
    {
        var data = new JObject { ["sceneName"] = scene, ["sourceName"] = source };
        return new JObject { ["sceneName"] = scene, ["sceneItemId"] = Request("GetSceneItemId", data).Value<int>("sceneItemId") };
    }

    private bool IsPlaying(JObject media) => Request("GetMediaInputStatus", media).Value<string>("mediaState") == "OBS_MEDIA_STATE_PLAYING";
    private bool Flag(string request, string field, JObject? data = null) => Request(request, data).Value<bool>(field);
    private JObject Request(string request, JObject? data = null) => send(request, data);
    private static JObject Filter(string source, string filter) => new() { ["sourceName"] = source, ["filterName"] = filter };
    private static JObject Data(string name, JToken value) => new() { [name] = value };
    private static string State(bool active) => active ? "on" : "off";
    private static int? Duration(string text) => int.TryParse(text, CultureInfo.InvariantCulture, out var duration) ? duration : null;
}
