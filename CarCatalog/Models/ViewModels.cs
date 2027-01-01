using CarCatalog.Services;

namespace CarCatalog.Models;

public class CatalogFilter
{
    public string? Q { get; set; }
    public string? Mark { get; set; }
    public string? Model { get; set; }
    public string? Body { get; set; }
    public string? Engine { get; set; }
    public string? Transmission { get; set; }
    public string? Drive { get; set; }
    public int? YearFrom { get; set; }
    public int? YearTo { get; set; }
    public int? PowerFrom { get; set; }
    public int? PowerTo { get; set; }
    public int? PriceFrom { get; set; }
    public int? PriceTo { get; set; }
    public string? Spec { get; set; }
    public string? SpecValue { get; set; }
    public string? Sort { get; set; }
    public int Page { get; set; } = 1;

    public bool HasSpecFilter => !string.IsNullOrWhiteSpace(Spec) && !string.IsNullOrWhiteSpace(SpecValue);

    public Dictionary<string, string?> ToRoute(int page) => new()
    {
        ["q"] = Q, ["mark"] = Mark, ["model"] = Model, ["body"] = Body, ["engine"] = Engine,
        ["transmission"] = Transmission, ["drive"] = Drive,
        ["yearFrom"] = YearFrom?.ToString(), ["yearTo"] = YearTo?.ToString(),
        ["powerFrom"] = PowerFrom?.ToString(), ["powerTo"] = PowerTo?.ToString(),
        ["priceFrom"] = PriceFrom?.ToString(), ["priceTo"] = PriceTo?.ToString(),
        ["spec"] = Spec, ["specValue"] = SpecValue,
        ["sort"] = Sort, ["page"] = page > 1 ? page.ToString() : null,
    };

    public Dictionary<string, string?> WithoutSpec()
    {
        var route = ToRoute(1);
        route["spec"] = null;
        route["specValue"] = null;
        return route;
    }
}

public record Choice(string Value, string Label);

public record CatalogViewModel(
    CatalogFilter Filter,
    IReadOnlyList<Car> Cars,
    int Total,
    int PageCount,
    bool IsEmpty,
    bool HasModels,
    IReadOnlyList<Choice> Marks,
    IReadOnlyList<Choice> Models,
    IReadOnlyList<Choice> Bodies,
    IReadOnlyList<Choice> Engines,
    IReadOnlyList<Choice> Transmissions,
    IReadOnlyList<Choice> Drives);

public class ModelFilter
{
    public string? Q { get; set; }
    public string? Mark { get; set; }
    public string? Specs { get; set; }
    public int Page { get; set; } = 1;

    public Dictionary<string, string?> ToRoute(int page) => new()
    {
        ["q"] = Q, ["mark"] = Mark, ["specs"] = Specs, ["page"] = page > 1 ? page.ToString() : null,
    };
}

public record ModelRow(
    string Id, string Name, string? CyrillicName, string MarkId, string MarkName, string? MarkCyrillicName,
    string? Class, int? YearFrom, int? YearTo, int Cars);

public record ModelListViewModel(
    ModelFilter Filter, IReadOnlyList<ModelRow> Rows, int Total, int WithSpecs, int PageCount, IReadOnlyList<Choice> Marks);

public record SpecRow(string Key, string Label, string Value, string RawValue);

public record SpecSection(string Name, IReadOnlyList<SpecRow> Rows);

public record CarViewModel(
    Car Car,
    IReadOnlyList<SpecSection> Specs,
    IReadOnlyList<IGrouping<string, OptionDefinition>> Options,
    IReadOnlyList<Car> Siblings);

public record CompareRow(
    string Label,
    IReadOnlyList<string?> Values,
    string? SpecKey = null,
    IReadOnlyList<string?>? RawValues = null)
{
    public bool Differs => Values.Distinct().Count() > 1;
}

public record CompareSection(string Name, IReadOnlyList<CompareRow> Rows);

public record CompareViewModel(
    IReadOnlyList<Car> Cars,
    IReadOnlyList<CompareSection> Specs,
    IReadOnlyList<CompareSection> Options);

public record ImportViewModel(ImportResult? Result, string? FileName, string? Error);

public static class CarDisplay
{
    public static string Title(this Car car) =>
        $"{car.Configuration.Generation.Model.Mark.Name} {car.Configuration.Generation.Model.Name}";

    public static string Version(this Car car) =>
        car.TrimName is null ? car.Name : $"{car.Name}, {car.TrimName}";

    public static string Years(this Car car) => Years(car.Configuration.Generation.YearFrom, car.Configuration.Generation.YearTo);

    public static string Years(int? from, int? to)
    {
        if (from is null && to is null) return "—";
        return from == to ? $"{from}" : $"{from}–{to}";
    }

    public static string? Price(this Car car) => (car.PriceFrom, car.PriceTo) switch
    {
        (null or 0, null or 0) => null,
        (null or 0, var to) => $"до {to:N0} ₽",
        (var from, null or 0) => $"от {from:N0} ₽",
        var (from, to) when from == to => $"{from:N0} ₽",
        var (from, to) => $"{from:N0} – {to:N0} ₽",
    };
}
