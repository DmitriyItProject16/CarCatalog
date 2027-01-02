using System.Text.Json;
using CarCatalog.Data;
using CarCatalog.Models;
using Microsoft.EntityFrameworkCore;

namespace CarCatalog.Services;

public class CatalogQueries(CatalogDbContext db)
{
    public const int PageSize = 50;
    public const int ModelPageSize = 100;
    public const int MaxCompared = 10;

    private IQueryable<Car> CarsWithPath => db.Cars.AsNoTracking().Include(c => c.Configuration.Generation.Model.Mark);

    public async Task<CatalogViewModel> SearchAsync(CatalogFilter f)
    {
        var models = f.Mark is null
            ? []
            : await db.Models.Where(m => m.MarkId == f.Mark && m.Generations.Any(g => g.Configurations.Any(c => c.Cars.Any()))).OrderBy(m => m.Name)
                .Select(m => new Choice(m.Id, m.Name)).ToListAsync();
        if (models.All(m => m.Value != f.Model)) f.Model = null;

        var scoped = ScopeByMarkModel(db.Cars.AsNoTracking(), f);
        var bodies = await scoped
            .Where(c => c.Configuration.BodyType != null)
            .Select(c => c.Configuration.BodyType!)
            .Distinct()
            .ToListAsync();
        var bodyChoices = bodies.Select(b => new Choice(b, SpecCatalog.BodyTypeLabel(b))).OrderBy(c => c.Label).ToList();
        var engineChoices = await ChoicesAsync(scoped.Select(c => c.EngineType));
        var transmissionChoices = await ChoicesAsync(scoped.Select(c => c.Transmission));
        var driveChoices = await ChoicesAsync(scoped.Select(c => c.Drive));
        var optionChoices = await OptionChoicesAsync(scoped);

        if (f.Mark is not null)
        {
            if (f.Body is not null && bodyChoices.All(c => c.Value != f.Body)) f.Body = null;
            if (f.Engine is not null && engineChoices.All(c => c.Value != f.Engine)) f.Engine = null;
            if (f.Transmission is not null && transmissionChoices.All(c => c.Value != f.Transmission)) f.Transmission = null;
            if (f.Drive is not null && driveChoices.All(c => c.Value != f.Drive)) f.Drive = null;
        }

        var query = Sort(Filter(CarsWithPath, f), f.Sort);
        int total, pageCount;
        List<Car> cars;
        if (f.HasInMemoryFilter)
        {
            var candidates = await query.Select(c => new { c.Id, c.SpecsJson, c.OptionsJson }).ToListAsync();
            var matchedIds = candidates
                .Where(c => MatchesInMemoryFilters(c.SpecsJson, c.OptionsJson, f))
                .Select(c => c.Id)
                .ToList();
            total = matchedIds.Count;
            pageCount = Math.Max(1, (total + PageSize - 1) / PageSize);
            f.Page = Math.Clamp(f.Page, 1, pageCount);
            var pageIds = matchedIds.Skip((f.Page - 1) * PageSize).Take(PageSize).ToList();
            var found = pageIds.Count == 0 ? [] : await CarsWithPath.Where(c => pageIds.Contains(c.Id)).ToListAsync();
            cars = found.OrderBy(c => pageIds.IndexOf(c.Id)).ToList();
        }
        else
        {
            total = await query.CountAsync();
            pageCount = Math.Max(1, (total + PageSize - 1) / PageSize);
            f.Page = Math.Clamp(f.Page, 1, pageCount);
            cars = await query.Skip((f.Page - 1) * PageSize).Take(PageSize).ToListAsync();
        }

        return new CatalogViewModel(
            f, cars, total, pageCount,
            total == 0 && !await db.Cars.AnyAsync(),
            await db.Models.AnyAsync(),
            await db.Marks.Where(m => m.Models.Any(x => x.Generations.Any(g => g.Configurations.Any(c => c.Cars.Any())))).OrderBy(m => m.Name).Select(m => new Choice(m.Id, m.Name)).ToListAsync(),
            models,
            bodyChoices,
            engineChoices,
            transmissionChoices,
            driveChoices,
            optionChoices);
    }

    public async Task<List<ExportMarkDto>> ExportAsync(CatalogFilter f, CancellationToken ct = default)
    {
        if (f.Mark is null || (f.Model is not null && !await db.Models.AnyAsync(m => m.Id == f.Model && m.MarkId == f.Mark, ct)))
            f.Model = null;

        var cars = await Sort(Filter(CarsWithPath, f), f.Sort).ToListAsync(ct);
        if (f.HasInMemoryFilter)
            cars = cars.Where(c => MatchesInMemoryFilters(c.SpecsJson, c.OptionsJson, f)).ToList();
        return cars
            .GroupBy(c => c.Configuration.Generation.Model.Mark.Id)
            .Select(markGroup =>
            {
                var mark = markGroup.First().Configuration.Generation.Model.Mark;
                var models = markGroup
                    .GroupBy(c => c.Configuration.Generation.Model.Id)
                    .Select(modelGroup =>
                    {
                        var model = modelGroup.First().Configuration.Generation.Model;
                        var generations = modelGroup
                            .GroupBy(c => c.Configuration.Generation.Id)
                            .Select(genGroup =>
                            {
                                var gen = genGroup.First().Configuration.Generation;
                                var configurations = genGroup
                                    .GroupBy(c => c.Configuration.Id)
                                    .Select(cfgGroup =>
                                    {
                                        var cfg = cfgGroup.First().Configuration;
                                        var modifications = cfgGroup
                                            .Select(c => new ModificationDto(
                                                c.Id, c.Name, c.TrimName, c.PriceFrom, c.PriceTo,
                                                c.ReadOptions(), c.ReadSpecs()))
                                            .ToList();
                                        return new ConfigurationDto(cfg.Id, cfg.Name, cfg.BodyType, modifications);
                                    })
                                    .ToList();
                                return new GenerationDto(gen.Id, gen.Name, gen.YearFrom, gen.YearTo, configurations);
                            })
                            .ToList();
                        return new ModelDto(model.Id, model.Name, model.CyrillicName, model.Class, model.YearFrom, model.YearTo, generations);
                    })
                    .ToList();
                return new ExportMarkDto(mark.Id, mark.Name, mark.CyrillicName, mark.Country, models);
            })
            .ToList();
    }

    public async Task<ModelListViewModel> ListModelsAsync(ModelFilter f)
    {
        var all = await db.Models
            .Where(m => f.Mark == null || m.MarkId == f.Mark)
            .Select(m => new ModelRow(
                m.Id, m.Name, m.CyrillicName, m.MarkId, m.Mark.Name, m.Mark.CyrillicName, m.Class, m.YearFrom, m.YearTo,
                m.Generations.SelectMany(g => g.Configurations).SelectMany(c => c.Cars).Count()))
            .ToListAsync();

        // Отбор в памяти: SQLite не умеет сравнивать кириллицу без учёта регистра.
        var words = (f.Q ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = all
            .Where(m => f.Specs switch { "with" => m.Cars > 0, "without" => m.Cars == 0, _ => true })
            .Where(m => words.All(w => $"{m.Id} {m.MarkName} {m.MarkCyrillicName} {m.Name} {m.CyrillicName}"
                .Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(m => m.MarkName, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var pageCount = Math.Max(1, (rows.Count + ModelPageSize - 1) / ModelPageSize);
        f.Page = Math.Clamp(f.Page, 1, pageCount);
        return new ModelListViewModel(
            f, rows.Skip((f.Page - 1) * ModelPageSize).Take(ModelPageSize).ToList(), rows.Count, rows.Count(m => m.Cars > 0), pageCount,
            await db.Marks.OrderBy(m => m.Name).Select(m => new Choice(m.Id, m.Name)).ToListAsync());
    }

    public async Task<CarViewModel?> GetCarAsync(string id)
    {
        var car = await CarsWithPath.FirstOrDefaultAsync(c => c.Id == id);
        if (car is null) return null;

        var values = car.ReadSpecs();
        var specs = SpecCatalog.GroupsFor(values.Keys)
            .Select(g => new SpecSection(g.Name, g.Specs
                .Select(s => (s.Key, s.Label, Value: SpecCatalog.Format(s, values), Raw: SpecCatalog.RawValue(s, values)))
                .Where(r => r.Value is not null && r.Raw is not null)
                .Select(r => new SpecRow(r.Key, r.Label, r.Value!, r.Raw!)).ToList()))
            .Where(s => s.Rows.Count > 0).ToList();

        var siblings = await CarsWithPath
            .Where(c => c.ConfigurationId == car.ConfigurationId && c.Id != id)
            .OrderBy(c => c.Power).ThenBy(c => c.Name).ToListAsync();

        return new CarViewModel(car, specs, SpecCatalog.OptionsFor(car.ReadOptions()).ToList(), siblings);
    }

    public async Task<CompareViewModel> CompareAsync(IEnumerable<string> ids)
    {
        var order = ids.Distinct().Take(MaxCompared).ToList();
        var found = await CarsWithPath.Where(c => order.Contains(c.Id)).ToListAsync();
        var cars = found.OrderBy(c => order.IndexOf(c.Id)).ToList();

        var specs = cars.Select(c => c.ReadSpecs()).ToList();
        var specSections = SpecCatalog.GroupsFor(specs.SelectMany(s => s.Keys))
            .Select(g => new CompareSection(g.Name, g.Specs
                .Select(s => new CompareRow(
                    s.Label,
                    specs.Select(v => SpecCatalog.Format(s, v)).ToList(),
                    s.Key,
                    specs.Select(v => SpecCatalog.RawValue(s, v)).ToList(),
                    SpecCatalog.BestFlags(s, specs)))
                .Where(r => r.Values.Any(v => v is not null)).ToList()))
            .Where(s => s.Rows.Count > 0).ToList();

        // У авто без списка опций значение неизвестно, это не то же самое, что «нет».
        var options = cars.Select(c => c.ReadOptions().ToHashSet()).ToList();
        var optionSections = SpecCatalog.OptionsFor(options.SelectMany(o => o))
            .Select(g => new CompareSection(g.Key, g
                .Select(o => new CompareRow(o.Label, options
                    .Select(set => set.Count == 0 ? null : set.Contains(o.Key) ? "есть" : "нет").ToList()))
                .ToList()))
            .ToList();

        return new CompareViewModel(cars, specSections, optionSections);
    }

    private static IQueryable<Car> Filter(IQueryable<Car> query, CatalogFilter f)
    {
        foreach (var word in (f.Q ?? "").ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            query = query.Where(c => c.SearchText.Contains(word));

        if (f.Mark is not null) query = query.Where(c => c.Configuration.Generation.Model.MarkId == f.Mark);
        if (f.Model is not null) query = query.Where(c => c.Configuration.Generation.ModelId == f.Model);
        if (f.Body is not null) query = query.Where(c => c.Configuration.BodyType == f.Body);
        if (f.Engine is not null) query = query.Where(c => c.EngineType == f.Engine);
        if (f.Transmission is not null) query = query.Where(c => c.Transmission == f.Transmission);
        if (f.Drive is not null) query = query.Where(c => c.Drive == f.Drive);
        if (f.YearFrom is not null)
            query = query.Where(c => c.Configuration.Generation.YearTo == null || c.Configuration.Generation.YearTo >= f.YearFrom);
        if (f.YearTo is not null) query = query.Where(c => c.Configuration.Generation.YearFrom <= f.YearTo);
        if (f.PowerFrom is not null) query = query.Where(c => c.Power >= f.PowerFrom);
        if (f.PowerTo is not null) query = query.Where(c => c.Power <= f.PowerTo);
        if (f.PriceFrom is not null) query = query.Where(c => (c.PriceTo ?? c.PriceFrom) >= f.PriceFrom);
        if (f.PriceTo is not null) query = query.Where(c => (c.PriceFrom ?? c.PriceTo) <= f.PriceTo);
        if (f.HasSpecFilter)
        {
            var specKeyToken = $"\"{f.Spec}\":";
            query = query.Where(c => c.SpecsJson.Contains(specKeyToken));
        }
        if (f.ClearanceFrom is not null || f.ClearanceTo is not null)
            query = query.Where(c => c.SpecsJson.Contains("\"clearance\":"));
        if (f.ConsumptionFrom is not null || f.ConsumptionTo is not null)
            query = query.Where(c => c.SpecsJson.Contains("\"consumption_mixed\":"));
        if (f.BootFrom is not null || f.BootTo is not null)
            query = query.Where(c => c.SpecsJson.Contains("\"boot_volume\":"));
        foreach (var opt in f.OptionList)
        {
            var token = $"\"{opt.ToLowerInvariant()}\"";
            query = query.Where(c => c.OptionsJson.ToLower().Contains(token));
        }
        return query;
    }

    private static IQueryable<Car> ScopeByMarkModel(IQueryable<Car> query, CatalogFilter f)
    {
        if (f.Mark is not null) query = query.Where(c => c.Configuration.Generation.Model.MarkId == f.Mark);
        if (f.Model is not null) query = query.Where(c => c.Configuration.Generation.ModelId == f.Model);
        return query;
    }

    private static bool MatchesInMemoryFilters(string specsJson, string optionsJson, CatalogFilter f)
    {
        if (f.OptionList.Count > 0)
        {
            var options = JsonSerializer.Deserialize<List<string>>(optionsJson) ?? [];
            var set = options.ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!f.OptionList.All(set.Contains)) return false;
        }

        if (f.HasSpecFilter || f.HasExtraSpecRanges)
        {
            using var doc = JsonDocument.Parse(specsJson);
            var root = doc.RootElement;
            if (f.HasSpecFilter)
            {
                if (!root.TryGetProperty(f.Spec!, out var val)) return false;
                var raw = SpecCatalog.RawValue(val);
                if (raw is null || !string.Equals(raw, f.SpecValue!, StringComparison.OrdinalIgnoreCase)) return false;
            }
            if (!SpecCatalog.MatchesSpecRange(root, "clearance", f.ClearanceFrom, f.ClearanceTo)) return false;
            if (!SpecCatalog.MatchesSpecRange(root, "consumption_mixed", f.ConsumptionFrom, f.ConsumptionTo)) return false;
            if (!SpecCatalog.MatchesSpecRange(root, "boot_volume", f.BootFrom, f.BootTo)) return false;
        }

        return true;
    }

    private static async Task<List<Choice>> OptionChoicesAsync(IQueryable<Car> scoped)
    {
        var rawLists = await scoped
            .Where(c => c.OptionsJson != "[]" && c.OptionsJson != "")
            .Select(c => c.OptionsJson)
            .Distinct()
            .ToListAsync();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var json in rawLists)
        {
            var list = JsonSerializer.Deserialize<List<string>>(json);
            if (list is null) continue;
            foreach (var key in list)
                if (!string.IsNullOrWhiteSpace(key)) keys.Add(key);
        }
        return keys
            .Select(k => new Choice(k, SpecCatalog.OptionLabel(k)))
            .OrderBy(c => c.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static IQueryable<Car> Sort(IQueryable<Car> query, string? sort)
    {
        var ordered = sort switch
        {
            "power" => query.OrderByDescending(c => c.Power),
            "acceleration" => query.OrderBy(c => c.Acceleration == null).ThenBy(c => c.Acceleration),
            "price" => query.OrderBy(c => c.PriceFrom == null).ThenBy(c => c.PriceFrom),
            "price-desc" => query.OrderByDescending(c => c.PriceFrom),
            "year" => query.OrderByDescending(c => c.Configuration.Generation.YearFrom),
            _ => query.OrderBy(c => c.Configuration.Generation.Model.Mark.Name),
        };
        return ordered
            .ThenBy(c => c.Configuration.Generation.Model.Name)
            .ThenByDescending(c => c.Configuration.Generation.YearFrom)
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id);
    }

    private static async Task<List<Choice>> ChoicesAsync(IQueryable<string?> values) =>
        await values.Where(v => v != null).Distinct().OrderBy(v => v).Select(v => new Choice(v!, v!)).ToListAsync();
}
