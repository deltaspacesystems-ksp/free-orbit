using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Kosmos;

/// <summary>Plik <c>mod.json</c>.</summary>
public sealed record ModInfo
{
    /// <summary>
    /// Wersja formatu plików, na którą napisano mod; patrz
    /// <see cref="Content.Format"/>.
    /// </summary>
    public required int Format { get; init; }

    /// <summary>Nazwa dla ludzi.</summary>
    public required string Name { get; init; }

    /// <summary>Wersja moda, dowolny tekst.</summary>
    public required string Version { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(ModInfo))]
[JsonSerializable(typeof(Body))]
[JsonSerializable(typeof(Rocket))]
sealed partial class ContentJson : JsonSerializerContext;

/// <summary>
/// Zawartość gry z folderu mods. Gra podstawowa to mod "core" i przechodzi tą
/// samą drogą co każdy inny. Plik o tej samej nazwie w późniejszym modzie
/// nadpisuje tylko te pola, które podaje.
/// </summary>
public sealed class Content
{
    /// <summary>
    /// Wersja formatu plików. Podnosić tylko przy zmianie, która psuje stare
    /// mody.
    /// </summary>
    public const int Format = 1;

    /// <summary>Limit ciał, taki sam jak bodies[] w common.glsl.</summary>
    public const int MaxBodies = 16;

    /// <summary>
    /// Limit ciał z mapami, taki sam jak MAX_MAPPED w terrain.glsl.
    /// </summary>
    public const int MaxMapped = 4;

    const string BaseMod = "core";

    static readonly JsonDocumentOptions Lenient = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    // "bodies/nova" -> pola scalone ze wszystkich modów.
    Dictionary<string, JsonObject> merged = [];

    Content() { }

    /// <summary>Ciała według nazwy pliku.</summary>
    public OrderedDictionary<string, Body> Bodies { get; private set; } = [];

    /// <summary>Mapy powierzchni według nazwy pliku.</summary>
    public Dictionary<string, SurfaceMap> Maps { get; private set; } = [];

    /// <summary>Rakiety według nazwy pliku.</summary>
    public OrderedDictionary<string, Rocket> Rockets { get; private set; } =
        [];

    /// <summary>Nazwy i wersje wczytanych modów.</summary>
    public List<string> Mods { get; } = [];

    /// <summary>Mody pominięte z powodu błędu, razem z powodem.</summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Odcisk całej zawartości: ten sam zestaw modów daje ten sam tekst.
    /// Pilnuje zapisów i gry w sieci.
    /// </summary>
    public string Fingerprint { get; private set; } = "";

    /// <summary>
    /// Wczytuje wszystkie mody. Mod z błędem jest pomijany i trafia do
    /// <see cref="Errors"/>.
    /// </summary>
    /// <param name="gameMods">Folder z grą podstawową.</param>
    /// <param name="playerMods">
    /// Drugi folder na mody gracza; może nie istnieć.
    /// </param>
    /// <exception cref="InvalidDataException">
    /// Zepsuta jest sama gra podstawowa.
    /// </exception>
    public static Content Load(string gameMods, string? playerMods = null)
    {
        var content = new Content();
        content.Add(Path.Combine(gameMods, BaseMod));
        IEnumerable<string> others = new[] { gameMods, playerMods }
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.GetDirectories(folder!))
            .Where(folder => Path.GetFileName(folder) != BaseMod)
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase);
        foreach (string folder in others) content.TryAdd(folder);
        content.Fingerprint = content.ComputeFingerprint();
        return content;
    }

    /// <summary>Te same rakiety w innym układzie ciał; do testów.</summary>
    internal Content With(OrderedDictionary<string, Body> bodies) =>
        new() { Bodies = bodies, Rockets = Rockets };

    string ComputeFingerprint()
    {
        IEnumerable<string> lines = merged
            .OrderBy(file => file.Key, StringComparer.Ordinal)
            .Select(file => $"{file.Key} {file.Value.ToJsonString()}")
            // Reszta map to sam wygląd, więc nie psuje zapisów.
            .Concat(Maps
                .Where(map => map.Value.Kind == MapKind.Height)
                .OrderBy(map => map.Key, StringComparer.Ordinal)
                .Select(map => $"maps/{map.Key} {map.Value.Hash}"));
        byte[] text = Encoding.UTF8.GetBytes(string.Join('\n', lines));
        return Convert.ToHexString(SHA256.HashData(text));
    }

    void TryAdd(string folder)
    {
        try
        {
            Add(folder);
        }
        catch (Exception e) when (e is JsonException or IOException
            or UnauthorizedAccessException or InvalidDataException)
        {
            Errors.Add($"{Path.GetFileName(folder)}: {e.Message}");
        }
    }

    // Wszystko albo nic: zepsuty mod nie zostawia po sobie połowy zmian.
    void Add(string folder)
    {
        ModInfo info = ReadInfo(Path.Combine(folder, "mod.json"));
        var files = merged.ToDictionary(
            file => file.Key,
            file => (JsonObject)file.Value.DeepClone());
        var maps = AddMaps(folder);
        var bodies = WithSurfaces(
            AddKind(
                folder, "bodies", files, Bodies,
                ContentJson.Default.Body, ContentRules.Check),
            maps);
        var rockets = AddKind(
            folder, "rockets", files, Rockets,
            ContentJson.Default.Rocket, ContentRules.Check);
        ContentRules.CheckWhole(bodies, rockets);

        (merged, Maps, Bodies, Rockets) = (files, maps, bodies, rockets);
        Mods.Add($"{info.Name} {info.Version}");
    }

    Dictionary<string, SurfaceMap> AddMaps(string folder)
    {
        var result = new Dictionary<string, SurfaceMap>(Maps);
        string mapsFolder = Path.Combine(folder, "maps");
        if (!Directory.Exists(mapsFolder)) return result;

        // Rozpakowanie to większość czasu startu gry, więc każda mapa ma
        // własny rdzeń.
        var loaded = Directory
            .GetFiles(mapsFolder)
            .AsParallel()
            .Select(path => (
                Name: Path.GetFileName(path).ToLowerInvariant(),
                Map: SurfaceMap.Load(path)));
        try
        {
            foreach (var (name, map) in loaded) result[name] = map;
        }
        catch (AggregateException e)
            when (e.InnerException is InvalidDataException inner)
        {
            throw inner;
        }
        return result;
    }

    static OrderedDictionary<string, Body> WithSurfaces(
        OrderedDictionary<string, Body> bodies,
        Dictionary<string, SurfaceMap> maps)
    {
        SurfaceMap? Find(string name, MapKind kind) =>
            maps.GetValueOrDefault(name.ToLowerInvariant()) is { } map
                && map.Kind == kind ? map : null;

        var result = new OrderedDictionary<string, Body>();
        foreach (var (id, body) in bodies)
        {
            if (body.Maps is not { } name)
            {
                result[id] = body;
                continue;
            }
            SurfaceMap color = Find($"{name}.color", MapKind.Color)
                ?? throw new InvalidDataException(
                    $"bodies/{id}.json: nie ma mapy maps/{name}.color");
            result[id] = body with
            {
                Surface = new(
                    color,
                    Find($"{name}.height", MapKind.Height),
                    Find($"{name}.lights", MapKind.Lights)),
            };
        }
        return result;
    }

    static ModInfo ReadInfo(string file)
    {
        ModInfo info =
            Parse(file, ReadObject(file), ContentJson.Default.ModInfo);
        return info.Format <= Format
            ? info
            : throw new InvalidDataException(
                "wymaga nowszej wersji gry "
                + $"(format {info.Format}, gra zna {Format})");
    }

    // Kopia elementów jednego rodzaju z dołożonymi plikami tego moda.
    static OrderedDictionary<string, T> AddKind<T>(
        string folder,
        string kind,
        Dictionary<string, JsonObject> files,
        OrderedDictionary<string, T> existing,
        JsonTypeInfo<T> type,
        Action<string, T> check)
    {
        var result = new OrderedDictionary<string, T>(existing);
        string kindFolder = Path.Combine(folder, kind);
        if (!Directory.Exists(kindFolder)) return result;

        IEnumerable<string> paths = Directory
            .GetFiles(kindFolder, "*.json")
            .Order(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            string id =
                Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            JsonObject json = MergeFile(files, $"{kind}/{id}", path);
            T item = Parse(path, json, type);
            check(ShortName(path), item);
            result[id] = item;
        }
        return result;
    }

    static JsonObject MergeFile(
        Dictionary<string, JsonObject> files, string key, string path)
    {
        JsonObject json = ReadObject(path);
        if (!files.TryGetValue(key, out JsonObject? below))
            return files[key] = json;
        Merge(below, json);
        return below;
    }

    static void Merge(JsonObject target, JsonObject patch)
    {
        foreach (var (key, value) in patch)
        {
            if (value is JsonObject inner
                && target[key] is JsonObject existing)
                Merge(existing, inner);
            else
                target[key] = value?.DeepClone();
        }
    }

    static JsonObject ReadObject(string path)
    {
        try
        {
            string text = File.ReadAllText(path);
            return JsonNode.Parse(text, null, Lenient) as JsonObject
                ?? throw new JsonException(
                    "plik musi zawierać obiekt { ... }");
        }
        catch (JsonException e)
        {
            throw InFile(path, e);
        }
    }

    static T Parse<T>(string path, JsonObject json, JsonTypeInfo<T> type)
    {
        try
        {
            return json.Deserialize(type)!;
        }
        catch (Exception e) when (e is JsonException
            or InvalidOperationException)
        {
            throw InFile(path, e);
        }
    }

    static InvalidDataException InFile(string path, Exception e) =>
        new($"{ShortName(path)}: {e.Message}", e);

    // "bodies/nova.json": tyle wystarcza autorowi moda.
    static string ShortName(string path) =>
        $"{Path.GetFileName(Path.GetDirectoryName(path))}/"
        + Path.GetFileName(path);
}
