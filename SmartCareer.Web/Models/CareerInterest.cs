namespace SmartCareer.Web.Models;

public sealed class CareerInterest
{
    public int CareerId { get; set; }
    public Career Career { get; set; } = null!;
    public string ElementId { get; set; } = "";
    public decimal Value { get; set; }
    public string SourceVersion { get; set; } = "";

    public static IReadOnlyDictionary<string, string> Areas { get; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>
            {
                ["1.B.1.a"] = "Realistic",
                ["1.B.1.b"] = "Investigative",
                ["1.B.1.c"] = "Artistic",
                ["1.B.1.d"] = "Social",
                ["1.B.1.e"] = "Enterprising",
                ["1.B.1.f"] = "Conventional"
            });
}
