using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Kosmos.Modding;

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
[JsonSerializable(typeof(PartType))]
[JsonSerializable(typeof(Site))]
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

    /// <summary>Limit ciał w układzie.</summary>
    /// <summary>Najwięcej budynków na jednym kosmodromie.</summary>
    public const int MaxBuildings = 1500;

    public const int MaxBodies = 128;

    /// <summary>
    /// Ile ciał widać naraz, tyle co bodies[] w common.glsl. Reszta jest
    /// wtedy mniejsza od nich na ekranie.
    /// </summary>
    public const int MaxShown = 16;

    /// <summary>
    /// Ile ciał naraz ma mapy na karcie, tyle co MAX_MAPPED w terrain.glsl.
    /// </summary>
    public const int MaxMapped = 8;

    /// <summary>Limit modów z kodem; pilnuje rozmiaru migawek.</summary>
    public const int MaxCode = 8;

    const int LargestCode = 4 * 1024 * 1024;    // bajty

    const string BaseMod = "core";

    static readonly JsonDocumentOptions Lenient = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    // "bodies/nova" -> pola scalone ze wszystkich modów.
    Dictionary<string, JsonObject> merged = [];

    // Skróty plików DLL, do Fingerprint.
    readonly List<string> codeHashes = [];

    Content() { }

    /// <summary>Ciała według nazwy pliku.</summary>
    public OrderedDictionary<string, Body> Bodies { get; private set; } = [];

    /// <summary>Mapy powierzchni według nazwy pliku.</summary>
    public Dictionary<string, SurfaceMap> Maps { get; private set; } = [];

    /// <summary>Niebo tła; brak = same planety na czarnym.</summary>
    public StarMap? Sky { get; private set; }

    /// <summary>Kształty chmur; brak = chmur kłębiastych nie widać.
    /// </summary>
    public CloudField? Clouds { get; private set; }

    /// <summary>Plany gruntu wokół kosmodromów według nazwy pliku.</summary>
    public OrderedDictionary<string, SitePlan> Plans { get; private set; } =
        [];

    /// <summary>Drobne planetoidy na mapie albo null.</summary>
    public AsteroidBelt? Belt { get; private set; }

    /// <summary>Muzyka według nazwy pliku.</summary>
    public Dictionary<string, Sound.Track> Tracks { get; private set; } =
        [];

    /// <summary>Rakiety według nazwy pliku.</summary>
    public OrderedDictionary<string, Rocket> Rockets { get; private set; } =
        [];

    /// <summary>Części rakiet według nazwy pliku.</summary>
    public OrderedDictionary<string, PartType> Parts { get; private set; } =
        [];

    /// <summary>Budynki kosmodromów według nazwy pliku.</summary>
    public OrderedDictionary<string, Site> Sites { get; private set; } =
        [];

    /// <summary>Modele 3D według nazwy pliku.</summary>
    public OrderedDictionary<string, Model> Models { get; private set; } =
        [];

    /// <summary>Nazwy i wersje wczytanych modów.</summary>
    public List<string> Mods { get; } = [];

    /// <summary>Kod modów w C#, po jednym programie na mod.</summary>
    internal List<ModProgram> Code { get; } = [];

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
        new()
        {
            Bodies = bodies, Rockets = Rockets, Parts = Parts, Models = Models,
            Sites = Sites,
        };

    string ComputeFingerprint()
    {
        IEnumerable<string> lines = merged
            .OrderBy(file => file.Key, StringComparer.Ordinal)
            .Select(file => $"{file.Key} {file.Value.ToJsonString()}")
            // Reszta map to sam wygląd, więc nie psuje zapisów.
            .Concat(Maps
                .Where(map => map.Value.Kind == MapKind.Height)
                .OrderBy(map => map.Key, StringComparer.Ordinal)
                .Select(map => $"maps/{map.Key} {map.Value.Hash}"))
            .Concat(codeHashes);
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
        var models = AddModels(folder);
        var parts = AddKind(
            folder, "parts", files, Parts,
            ContentJson.Default.PartType, ContentRules.Check);
        foreach (var (id, part) in parts)
            CheckModels(
                $"parts/{id}", [part.Model, part.OpenModel], models);
        var sites = AddKind(
            folder, "sites", files, Sites,
            ContentJson.Default.Site, ContentRules.Check);
        foreach (var (id, site) in sites)
            CheckModels(
                $"sites/{id}", site.Buildings.Select(b => b.Model), models);
        // Mod może zmienić samą część, więc wszystkie składają się od nowa.
        foreach (string id in rockets.Keys.ToArray())
            rockets[id] = Assembly.Build(rockets[id], parts);
        ContentRules.CheckWhole(bodies, rockets, sites);
        var plans = AddPlans(folder, sites);
        var tracks = AddMusic(folder);
        StarMap? sky =
            FindSky(folder, "*.sky") is { } map ? new(map) : Sky;
        CloudField? clouds =
            FindSky(folder, "*.clouds") is { } field ? new(field) : Clouds;
        AsteroidBelt? belt =
            FindSky(folder, "*.belt") is { } file ? new(file) : Belt;
        AddCode(folder, info.Name);

        (merged, Maps, Bodies, Rockets) = (files, maps, bodies, rockets);
        (Parts, Models, Sites) = (parts, models, sites);
        (Sky, Belt, Tracks) = (sky, belt, tracks);
        (Clouds, Plans) = (clouds, plans);
        Mods.Add($"{info.Name} {info.Version}");
    }

    // Na końcu wczytywania moda, bo po tym nic nie może się już nie udać.
    void AddCode(string folder, string name)
    {
        string codeFolder = Path.Combine(folder, "code");
        if (!Directory.Exists(codeFolder)) return;
        string[] files =
        [
            .. Directory.GetFiles(codeFolder, "*.dll")
                // Kompilator kopiuje tu też bibliotekę gry, a ta jest
                // w samej grze.
                .Where(file => Path.GetFileName(file) != "FreeOrbit.Api.dll")
                .Order(StringComparer.OrdinalIgnoreCase),
        ];
        if (files.Length == 0) return;
        if (Code.Count == MaxCode)
            throw new InvalidDataException(
                $"too many mods with code, the limit is {MaxCode}");
        if (files.Sum(file => new FileInfo(file).Length) > LargestCode)
            throw new InvalidDataException("DLL too large, the limit is 4 MB");
        byte[][] images = [.. files.Select(File.ReadAllBytes)];
        Code.Add(new(name, images));
        codeHashes.AddRange(images.Select(image =>
            $"code/{Convert.ToHexString(SHA256.HashData(image))}"));
    }

    OrderedDictionary<string, Model> AddModels(string folder)
    {
        var result = new OrderedDictionary<string, Model>(Models);
        string modelsFolder = Path.Combine(folder, "models");
        if (!Directory.Exists(modelsFolder)) return result;
        IEnumerable<string> paths = Directory
            .GetFiles(modelsFolder, "*.model")
            .Order(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
            result[Path.GetFileNameWithoutExtension(path).ToLowerInvariant()]
                = Model.Load(path);
        return result;
    }

    Dictionary<string, Sound.Track> AddMusic(string folder)
    {
        var result = new Dictionary<string, Sound.Track>(Tracks);
        string musicFolder = Path.Combine(folder, "music");
        if (!Directory.Exists(musicFolder)) return result;
        foreach (string path in Directory.GetFiles(musicFolder, "*.music"))
            result[Path.GetFileNameWithoutExtension(path).ToLowerInvariant()]
                = new(path);
        return result;
    }

    // Niebo jest jedno, więc mod je podmienia, a nie dokłada.
    static string? FindSky(string folder, string pattern)
    {
        string skyFolder = Path.Combine(folder, "sky");
        return Directory.Exists(skyFolder)
            ? Directory.GetFiles(skyFolder, pattern)
                .Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault()
            : null;
    }

    static void CheckModels(
        string file, IEnumerable<string?> names,
        OrderedDictionary<string, Model> models)
    {
        string? missing = names.FirstOrDefault(name => name != null
            && !models.ContainsKey(name.ToLowerInvariant()));
        if (missing != null)
            throw new InvalidDataException(
                $"{file}.json: there is no model models/{missing}.model");
    }

    Dictionary<string, SurfaceMap> AddMaps(string folder)
    {
        var result = new Dictionary<string, SurfaceMap>(Maps);
        string mapsFolder = Path.Combine(folder, "maps");
        if (!Directory.Exists(mapsFolder)) return result;

        foreach (string path in Directory.GetFiles(mapsFolder))
            result[Path.GetFileName(path).ToLowerInvariant()] = new(path);
        return result;
    }

    OrderedDictionary<string, SitePlan> AddPlans(
        string folder, OrderedDictionary<string, Site> sites)
    {
        var result = new OrderedDictionary<string, SitePlan>(Plans);
        string sitesFolder = Path.Combine(folder, "sites");
        if (Directory.Exists(sitesFolder))
            foreach (string path in Directory
                .GetFiles(sitesFolder, "*.plan")
                .Order(StringComparer.OrdinalIgnoreCase))
                result[Path.GetFileNameWithoutExtension(path)
                    .ToLowerInvariant()] = new(path);
        if (result.Count > SitePlan.Most)
            throw new InvalidDataException(
                $"too many plans sites/*.plan, the limit is {SitePlan.Most}");
        foreach (var (id, site) in sites)
            if (site.Plan is { } name
                && !result.ContainsKey(name.ToLowerInvariant()))
                throw new InvalidDataException(
                    $"sites/{id}.json: there is no plan sites/{name}.plan");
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
                    $"bodies/{id}.json: there is no map maps/{name}.color");
            result[id] = body with
            {
                Surface = new(
                    color,
                    Find($"{name}.height", MapKind.Height),
                    Find($"{name}.lights", MapKind.Lights),
                    Find($"{name}.clouds", MapKind.Clouds)),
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
                "needs a newer version of the game "
                + $"(format {info.Format}, the game knows {Format})");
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
                    "the file must contain an object { ... }");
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
