using System.Text.Json;

namespace SmartCareer.Web.Services.CareerMatching;

// Reviewed subset of the pinned O*NET 31.0 Work Styles Impact (WI) table.
// The JSON stores the six verified element IDs and the source hash, not student data.
internal sealed class WorkStyleCatalog
{
    internal static readonly (string Id, string Name)[] Dimensions =
    [
        ("1.D.3.c", "Dependability"), ("1.D.3.b", "Attention to Detail"),
        ("1.D.1.f", "Adaptability"), ("1.D.2.d", "Cooperation"),
        ("1.D.1.e", "Initiative"), ("1.D.1.h", "Perseverance")
    ];

    private sealed record Dataset(string Source, string SourceSha256, string Scale,
        string[] Elements, Dictionary<string, decimal[]> Profiles);

    private readonly Dictionary<string, decimal[]> profiles = new();

    public WorkStyleCatalog(IWebHostEnvironment environment)
    {
        var path = Path.Combine(environment.ContentRootPath, "Data", "Catalogs", "occupation-work-styles-31.0.json");
        if (!File.Exists(path)) return;
        Dataset? data;
        try
        {
            data = JsonSerializer.Deserialize<Dataset>(File.ReadAllText(path), JsonSerializerOptions.Web);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return;
        }
        if (data is { Source: "O*NET 31.0 work_styles.json", Scale: "WI" } &&
            data.SourceSha256 == "8838628AAC90141A36FC5F95C8A4AFBCAD85536A3EE0FF4A817201B1FAC0491C" &&
            data.Elements != null && data.Profiles != null &&
            data.Elements.SequenceEqual(Dimensions.Select(dim => dim.Id)))
            profiles = data.Profiles;
    }

    public decimal? Impact(string code, string id)
    {
        var index = Array.FindIndex(Dimensions, dim => dim.Id == id);
        if (index < 0 || !profiles.TryGetValue(code, out var values) || values == null || values.Length != Dimensions.Length ||
            values.Any(v => v is < -3 or > 3)) return null;
        return values[index];
    }
}
