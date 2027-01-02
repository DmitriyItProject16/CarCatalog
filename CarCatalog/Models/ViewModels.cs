using System.Globalization;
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
    public string? Options { get; set; }
    public int? YearFrom { get; set; }
    public int? YearTo { get; set; }
    public int? PowerFrom { get; set; }
    public int? PowerTo { get; set; }
    public int? PriceFrom { get; set; }
    public int? PriceTo { get; set; }
    public int? ClearanceFrom { get; set; }
    public int? ClearanceTo { get; set; }
    public double? ConsumptionFrom { get; set; }
    public double? ConsumptionTo { get; set; }
    public int? BootFrom { get; set; }
    public int? BootTo { get; set; }
    public string? Spec { get; set; }
    public string? SpecValue { get; set; }
    public string? Sort { get; set; }
    public int Page { get; set; } = 1;

    public bool HasSpecFilter => !string.IsNullOrWhiteSpace(Spec) && !string.IsNullOrWhiteSpace(SpecValue);

    public IReadOnlyList<string> OptionList => string.IsNullOrWhiteSpace(Options)
        ? []
        : Options.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public bool HasExtraSpecRanges =>
        ClearanceFrom is not null || ClearanceTo is not null ||
        ConsumptionFrom is not null || ConsumptionTo is not null ||
        BootFrom is not null || BootTo is not null;

    public bool HasInMemoryFilter => HasSpecFilter || OptionList.Count > 0 || HasExtraSpecRanges;

    public Dictionary<string, string?> ToRoute(int page) => new()
    {
        ["q"] = Q, ["mark"] = Mark, ["model"] = Model, ["body"] = Body, ["engine"] = Engine,
        ["transmission"] = Transmission, ["drive"] = Drive,
        ["options"] = OptionList.Count > 0 ? string.Join(',', OptionList) : null,
        ["yearFrom"] = YearFrom?.ToString(), ["yearTo"] = YearTo?.ToString(),
        ["powerFrom"] = PowerFrom?.ToString(), ["powerTo"] = PowerTo?.ToString(),
        ["priceFrom"] = PriceFrom?.ToString(), ["priceTo"] = PriceTo?.ToString(),
        ["clearanceFrom"] = ClearanceFrom?.ToString(), ["clearanceTo"] = ClearanceTo?.ToString(),
        ["consumptionFrom"] = ConsumptionFrom?.ToString("0.##", CultureInfo.InvariantCulture),
        ["consumptionTo"] = ConsumptionTo?.ToString("0.##", CultureInfo.InvariantCulture),
        ["bootFrom"] = BootFrom?.ToString(), ["bootTo"] = BootTo?.ToString(),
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

    public Dictionary<string, string?> WithoutOption(string optionKey)
    {
        var remaining = OptionList.Where(o => !string.Equals(o, optionKey, StringComparison.OrdinalIgnoreCase)).ToList();
        var route = ToRoute(1);
        route["options"] = remaining.Count > 0 ? string.Join(',', remaining) : null;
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
    IReadOnlyList<Choice> Drives,
    IReadOnlyList<Choice> Options);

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
    IReadOnlyList<string?>? RawValues = null,
    IReadOnlyList<bool>? BestFlags = null)
{
    public bool Differs => Values.Distinct().Count() > 1;
    public bool IsBest(int index) => BestFlags is not null && index < BestFlags.Count && BestFlags[index];
}

public record PagerViewModel(int Page, int PageCount, Func<int, Dictionary<string, string?>> RouteFor)
{
    public IReadOnlyList<int?> Pages()
    {
        var items = new List<int?>();
        if (PageCount <= 7)
        {
            for (var p = 1; p <= PageCount; p++) items.Add(p);
            return items;
        }

        items.Add(1);
        var start = Math.Max(2, Page - 2);
        var end = Math.Min(PageCount - 1, Page + 2);
        if (start > 2) items.Add(null);
        for (var p = start; p <= end; p++) items.Add(p);
        if (end < PageCount - 1) items.Add(null);
        items.Add(PageCount);
        return items;
    }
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
