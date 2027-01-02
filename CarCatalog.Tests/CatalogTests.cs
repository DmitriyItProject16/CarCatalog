using System.Net;
using System.Text;
using CarCatalog.Data;
using CarCatalog.Models;
using CarCatalog.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CarCatalog.Tests;

public class CatalogTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"carcatalog-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _app;

    public CatalogTests() => _app = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        b.UseSetting("ConnectionStrings:Default", $"Data Source={_dbPath};Pooling=False"));

    public void Dispose()
    {
        _app.Dispose();
        File.Delete(_dbPath);
    }

    private static string Mark(string id = "TEST", int power = 150, string extra = "") => $$"""
        {"id":"{{id}}","name":"Testa","cyrillic_name":"Теста","country":"Италия","models":[
          {"id":"{{id}}_ONE","name":"One","cyrillic_name":"Теста Один","class":"C","generations":[
            {"id":"{{id}}-g","name":null,"year_from":2020,"year_to":2024,"configurations":[
              {"id":"{{id}}-c","name":"Седан","body_type":"SEDAN","modifications":[
                {"complectation_id":"{{id}}-a","name":"2.0 AT","group_name":"Base","offers_price_from":2000000,"offers_price_to":2500000,
                 "options":["abs","brand-new-option"],
                 "specifications":{"engine_type":"Бензиновый","transmission":"Автомат","gear_type":"Полный","displacement":1998,"power":{{power}},"acceleration":8.1,"clearance":"238-251","mystery":"x"} },
                {"complectation_id":"{{id}}-b","name":"Electric","group_name":null,"offers_price_from":null,"offers_price_to":null,
                 "options":[],
                 "specifications":{"engine_type":"Электро","transmission":"Автомат","gear_type":"Полный","displacement":0,"power":300} }
              ]}]}]}]{{extra}}}
        """;

    private const string ModelList = """
        {"data":[{"id":"TEST","name":"Testa","cyrillic_name":"Теста","country":"Италия","models":[
          {"id":"TEST_ONE","mark_id":"TEST","name":"One","cyrillic_name":"Теста Один","year_from":2020,"year_to":2024,"class":"C"},
          {"id":"TEST_TWO","mark_id":"TEST","name":"Two","cyrillic_name":"Теста Два","year_from":2021,"year_to":2021,"class":null}
        ]}],"meta":{"cached":true}}
        """;

    private static string ModelOnly(string idField) =>
        $$"""{"{{idField}}":"TEST_ONE","generations":{{System.Text.Json.Nodes.JsonNode.Parse(Mark())!["models"]![0]!["generations"]!.ToJsonString()}}}""";

    private async Task<ImportResult> Import(string json, Encoding? encoding = null)
    {
        using var scope = _app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CatalogImporter>()
            .ImportAsync(new MemoryStream((encoding ?? Encoding.UTF8).GetBytes(json)));
    }

    private async Task<T> Query<T>(Func<CatalogQueries, Task<T>> query)
    {
        using var scope = _app.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<CatalogQueries>());
    }

    [Fact]
    public async Task Import_accepts_trailing_comma_and_is_idempotent()
    {
        Assert.Equal(new ImportResult(1, 1, 1, 1, 2, 0, 0), await Import($"[\n{Mark()},\n]\n"));
        Assert.Equal(new ImportResult(1, 0, 1, 0, 0, 0, 2), await Import($"[{Mark()}]"));
        Assert.Equal(new ImportResult(1, 0, 1, 0, 0, 1, 1), await Import($"[{Mark(power: 170)}]"));

        var car = await Query(q => q.GetCarAsync("TEST-a"));
        Assert.Equal(170, car!.Car.Power);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("[{\"name\":\"Без id\"}]")]
    [InlineData("{\"data\":[]}")]
    [InlineData("{\"data\":[{\"id\":\"1\",\"power\":100}]}")]
    [InlineData("{\"data\":[{\"id\":\"1\",\"model_id\":\"TEST_ONE\",\"mark_id\":\"TEST\",\"name\":\"I\"}]}")]
    [InlineData("{\"model_id\":\"UNKNOWN\",\"generations\":[]}")]
    public async Task Import_rejects_bad_files(string json) =>
        await Assert.ThrowsAsync<ImportException>(() => Import(json));

    [Theory]
    [InlineData(65001)]
    [InlineData(1251)]
    public async Task Model_list_imports_without_specs(int codePage)
    {
        var encoding = codePage == 1251 ? CodePagesEncodingProvider.Instance.GetEncoding(1251) : new UTF8Encoding(true);
        Assert.Equal(new ImportResult(1, 1, 2, 2, 0, 0, 0), await Import(ModelList, encoding));

        var row = Assert.Single((await Query(q => q.ListModelsAsync(new ModelFilter { Q = "теста ДВА", Specs = "without" }))).Rows);
        Assert.Equal(("TEST_TWO", "Теста Два", 2021), (row.Id, row.CyrillicName, row.YearFrom));
        Assert.Empty((await Query(q => q.SearchAsync(new CatalogFilter()))).Marks);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("model_id")]
    public async Task Specs_attach_by_model_id_and_survive_list_reimport(string idField)
    {
        await Import(ModelList);
        Assert.Equal(new ImportResult(1, 0, 1, 0, 2, 0, 0), await Import(ModelOnly(idField)));
        Assert.Equal(new ImportResult(1, 0, 2, 0, 0, 0, 0), await Import(ModelList.Replace("Testa", "Renamed")));

        var car = Assert.Single((await Query(q => q.SearchAsync(new CatalogFilter { Q = "renamed electric" }))).Cars);
        Assert.Equal("Renamed One", car.Title());
        var rows = (await Query(q => q.ListModelsAsync(new ModelFilter()))).Rows;
        Assert.Equal([2, 0], rows.Select(r => r.Cars));
    }

    [Fact]
    public async Task Failed_import_leaves_catalog_unchanged()
    {
        await Assert.ThrowsAsync<ImportException>(() => Import($"[{Mark()}, {{\"id\": oops}}]"));

        using var scope = _app.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Marks.AnyAsync());
    }

    [Theory]
    [InlineData("ТЕСТА один", 2)]
    [InlineData("testa electric", 1)]
    [InlineData("нет такого", 0)]
    public async Task Search_matches_words_in_any_case(string q, int expected)
    {
        await Import($"[{Mark()}]");
        Assert.Equal(expected, (await Query(s => s.SearchAsync(new CatalogFilter { Q = q }))).Total);
    }

    [Fact]
    public async Task Filters_combine()
    {
        await Import($"[{Mark()},{Mark("OTHER")}]");
        var filter = new CatalogFilter { Mark = "TEST", Body = "SEDAN", PowerFrom = 200, YearFrom = 2024, YearTo = 2025 };
        var result = await Query(q => q.SearchAsync(filter));
        Assert.Equal("TEST-b", Assert.Single(result.Cars).Id);
    }

    [Fact]
    public async Task Compare_keeps_order_and_separates_missing_from_absent()
    {
        await Import($"[{Mark()}]");
        var result = await Query(q => q.CompareAsync(["TEST-b", "TEST-a", "unknown"]));

        Assert.Equal(["TEST-b", "TEST-a"], result.Cars.Select(c => c.Id));
        var rows = result.Specs.SelectMany(s => s.Rows).ToDictionary(r => r.Label);
        Assert.Equal([null, "1998 см³"], rows["Объём двигателя"].Values);
        Assert.True(rows["Мощность"].Differs);
        Assert.False(rows["Привод"].Differs);
        Assert.Equal([null, "x"], rows["mystery"].Values);
        Assert.Equal([null, "есть"], result.Options.SelectMany(s => s.Rows).First().Values);
    }

    [Fact]
    public async Task Export_returns_filtered_json_compatible_with_import()
    {
        await Import($"[{Mark()},{Mark("OTHER")}]");
        var client = _app.CreateClient();

        var response = await client.GetAsync("/cars/export?mark=TEST&powerFrom=200");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.EndsWith(".json", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));

        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"cyrillic_name\": \"Теста\"", json);
        Assert.Contains("\"complectation_id\": \"TEST-b\"", json);
        Assert.DoesNotContain("TEST-a", json);
        Assert.DoesNotContain("OTHER", json);

        // Выгруженный JSON можно загрузить обратно без изменений.
        Assert.Equal(new ImportResult(1, 0, 1, 0, 0, 0, 1), await Import(json));
    }

    [Fact]
    public async Task Export_matches_search_model_normalization()
    {
        await Import($"[{Mark()},{Mark("OTHER")}]");
        var exported = await Query(q => q.ExportAsync(new CatalogFilter { Model = "OTHER_ONE" }));
        Assert.Equal(2, exported.Count);
    }

    [Fact]
    public async Task Compare_allows_up_to_ten_cars()
    {
        var marks = string.Join(',', Enumerable.Range(1, 6).Select(i => Mark($"M{i}")));
        await Import($"[{marks}]");
        var ids = Enumerable.Range(1, 6).SelectMany(i => new[] { $"M{i}-a", $"M{i}-b" }).ToList();

        var result = await Query(q => q.CompareAsync(ids));
        Assert.Equal(10, result.Cars.Count);
        Assert.Equal(ids.Take(10), result.Cars.Select(c => c.Id));
    }

    [Fact]
    public async Task Spec_filter_matches_cars_and_exports_same_subset()
    {
        await Import($"[{Mark(power: 150)},{Mark("OTHER", power: 200)}]");

        var byPower = await Query(q => q.SearchAsync(new CatalogFilter { Spec = "power", SpecValue = "150" }));
        Assert.Equal("TEST-a", Assert.Single(byPower.Cars).Id);

        var byUnknown = await Query(q => q.SearchAsync(new CatalogFilter { Spec = "mystery", SpecValue = "X" }));
        Assert.Equal(2, byUnknown.Total);

        var byClearanceAndMark = await Query(q => q.SearchAsync(new CatalogFilter { Mark = "OTHER", Spec = "clearance", SpecValue = "238-251" }));
        Assert.Equal("OTHER-a", Assert.Single(byClearanceAndMark.Cars).Id);

        var exported = await Query(q => q.ExportAsync(new CatalogFilter { Spec = "power", SpecValue = "150" }));
        var onlyCar = Assert.Single(exported).Models.Single().Generations!.Single().Configurations!.Single().Modifications!.Single();
        Assert.Equal("TEST-a", onlyCar.ComplectationId);
    }

    [Fact]
    public async Task Pages_render()
    {
        var client = _app.CreateClient();
        Assert.Contains("href=\"/import\"", await client.GetStringAsync("/"));
        await Import($"[{Mark()}]");

        Assert.Contains("TEST_ONE", await client.GetStringAsync("/models?specs=with"));
        var filteredPage = await client.GetStringAsync("/?mark=TEST&sort=price");
        Assert.Contains("/cars/TEST-a", filteredPage);
        Assert.Contains("href=\"/cars/export?mark=TEST&amp;sort=price\"", filteredPage);
        Assert.DoesNotContain("/cars/export", await client.GetStringAsync("/?q=нет+такого"));

        var detailsHtml = WebUtility.HtmlDecode(await client.GetStringAsync("/cars/TEST-a"));
        Assert.Contains("8,1", detailsHtml);
        Assert.Contains("href=\"/?spec=power&specValue=150\"", detailsHtml);

        var specPage = WebUtility.HtmlDecode(await client.GetStringAsync("/?spec=power&specValue=150"));
        Assert.Contains("active-filter", specPage);
        Assert.Contains("Мощность</strong> — 150 л.с.", specPage);
        Assert.Contains("/cars/TEST-a", specPage);
        Assert.DoesNotContain("/cars/TEST-b", specPage);

        var compareHtml = WebUtility.HtmlDecode(await client.GetStringAsync("/compare?ids=TEST-a,TEST-b"));
        Assert.Contains("class=\"wide\"", compareHtml);
        Assert.Contains("data-compare-ids=\"TEST-a,TEST-b\"", compareHtml);
        Assert.Contains("data-compare-save", compareHtml);
        Assert.Contains("/compare/export/csv?ids=TEST-a,TEST-b", compareHtml);
        Assert.Contains("/compare/export/json?ids=TEST-a,TEST-b", compareHtml);
        Assert.Contains("class=\"best\"", compareHtml);
        Assert.Contains("href=\"/?spec=power&specValue=150\"", compareHtml);
        Assert.Contains("href=\"/?options=abs\"", detailsHtml);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/cars/unknown")).StatusCode);
    }

    [Fact]
    public async Task Dependent_filters_scope_to_selected_mark_and_clear_stale_values()
    {
        const string hatchbackMark = """
            {"id":"HATCH","name":"Hatcha","models":[
              {"id":"HATCH_1","name":"One","generations":[
                {"id":"H-g","year_from":2022,"configurations":[
                  {"id":"H-c","name":"Хэтчбек","body_type":"HATCHBACK","modifications":[
                    {"complectation_id":"H-a","name":"1.5 MT","options":["esp"],
                     "specifications":{"engine_type":"Дизель","transmission":"Механика","gear_type":"Передний","power":110}}
                  ]}]}]}]}
            """;
        await Import($"[{Mark()},{hatchbackMark}]");

        var all = await Query(q => q.SearchAsync(new CatalogFilter()));
        Assert.Equal(2, all.Bodies.Count);
        Assert.Equal(3, all.Engines.Count);

        var scoped = await Query(q => q.SearchAsync(new CatalogFilter { Mark = "HATCH", Body = "SEDAN" }));
        Assert.Single(scoped.Bodies);
        Assert.Equal("HATCHBACK", scoped.Bodies[0].Value);
        Assert.Single(scoped.Engines);
        Assert.Equal("Дизель", scoped.Engines[0].Value);
        Assert.Null(scoped.Filter.Body);
        Assert.Single(scoped.Cars);
        Assert.Equal(["esp"], scoped.Options.Select(o => o.Value));
    }

    [Fact]
    public async Task Option_and_spec_range_filters_work_and_export_same_subset()
    {
        const string richMark = """
            {"id":"RICH","name":"Rich","models":[
              {"id":"RICH_1","name":"One","generations":[
                {"id":"R-g","year_from":2023,"configurations":[
                  {"id":"R-c","name":"Кроссовер","body_type":"ALLROAD","modifications":[
                    {"complectation_id":"R-1","name":"2.0","options":["abs","esp"],
                     "specifications":{"clearance":"238-251","consumption_mixed":7.6,"boot_volume":"182/520","power":180}},
                    {"complectation_id":"R-2","name":"1.6","options":["abs"],
                     "specifications":{"clearance":150,"consumption_mixed":5.4,"boot_volume":350,"power":120}}
                  ]}]}]}]}
            """;
        await Import($"[{richMark}]");

        var byOptions = await Query(q => q.SearchAsync(new CatalogFilter { Options = "abs,esp" }));
        Assert.Equal("R-1", Assert.Single(byOptions.Cars).Id);

        var byClearance = await Query(q => q.SearchAsync(new CatalogFilter { ClearanceFrom = 240 }));
        Assert.Equal("R-1", Assert.Single(byClearance.Cars).Id);

        var byConsumption = await Query(q => q.SearchAsync(new CatalogFilter { ConsumptionTo = 6.0 }));
        Assert.Equal("R-2", Assert.Single(byConsumption.Cars).Id);

        var byBoot = await Query(q => q.SearchAsync(new CatalogFilter { BootFrom = 400 }));
        Assert.Equal("R-1", Assert.Single(byBoot.Cars).Id);

        var exported = await Query(q => q.ExportAsync(new CatalogFilter { Options = "abs,esp", ClearanceFrom = 240 }));
        var onlyCar = Assert.Single(exported).Models.Single().Generations!.Single().Configurations!.Single().Modifications!.Single();
        Assert.Equal("R-1", onlyCar.ComplectationId);
    }

    [Fact]
    public async Task Compare_highlights_best_values_and_exports_csv_and_json()
    {
        await Import($"[{Mark()}]");
        var result = await Query(q => q.CompareAsync(["TEST-a", "TEST-b"]));
        var rows = result.Specs.SelectMany(s => s.Rows).ToDictionary(r => r.Label);

        Assert.False(rows["Мощность"].IsBest(0));
        Assert.True(rows["Мощность"].IsBest(1));
        Assert.False(rows["Привод"].IsBest(0));
        Assert.False(rows["Привод"].IsBest(1));

        var client = _app.CreateClient();
        var csvResp = await client.GetAsync("/compare/export/csv?ids=TEST-a,TEST-b");
        Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
        Assert.Equal("text/csv", csvResp.Content.Headers.ContentType?.MediaType);
        var csv = await csvResp.Content.ReadAsStringAsync();
        Assert.Contains("Раздел,Характеристика", csv);
        Assert.Contains("Мощность,150 л.с.,300 л.с.", csv);

        var jsonResp = await client.GetAsync("/compare/export/json?ids=TEST-a,TEST-b");
        Assert.Equal(HttpStatusCode.OK, jsonResp.StatusCode);
        Assert.Equal("application/json", jsonResp.Content.Headers.ContentType?.MediaType);
        var json = await jsonResp.Content.ReadAsStringAsync();
        Assert.Contains("\"TEST-a\"", json);
        Assert.Contains("\"TEST-b\"", json);
        Assert.Contains("Мощность", json);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/compare/export/csv?ids=")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/compare/export/json?ids=unknown")).StatusCode);
    }

    [Fact]
    public void Pager_computes_page_numbers_with_ellipsis()
    {
        var small = new PagerViewModel(2, 5, _ => []);
        Assert.Equal([1, 2, 3, 4, 5], small.Pages());

        var middle = new PagerViewModel(10, 20, _ => []);
        Assert.Equal([1, null, 8, 9, 10, 11, 12, null, 20], middle.Pages());

        var start = new PagerViewModel(2, 20, _ => []);
        Assert.Equal([1, 2, 3, 4, null, 20], start.Pages());

        var end = new PagerViewModel(19, 20, _ => []);
        Assert.Equal([1, null, 17, 18, 19, 20], end.Pages());
    }
}
