using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using CarCatalog.Models;
using CarCatalog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CarCatalog.Controllers;

public class CompareController(CatalogQueries queries) : Controller
{
    private static readonly JsonSerializerOptions ExportJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
    };

    [HttpGet("/compare")]
    public async Task<IActionResult> Index(string? ids) =>
        View(await queries.CompareAsync(ParseIds(ids)));

    [HttpGet("/compare/export/csv")]
    public async Task<IActionResult> ExportCsv(string? ids)
    {
        var model = await queries.CompareAsync(ParseIds(ids));
        if (model.Cars.Count == 0) return NotFound();

        var sb = new StringBuilder();
        var header = new List<string> { "Раздел", "Характеристика" };
        header.AddRange(model.Cars.Select(c => $"{c.Title()} {c.Configuration.Generation.Name} ({c.Version()})".Trim()));
        AppendCsvRow(sb, header);

        var summary = new CompareSection("Общее",
        [
            new("Цена", model.Cars.Select(c => c.Price()).ToList()),
            new("Кузов", model.Cars.Select(c => (string?)c.Configuration.Name).ToList()),
            new("Годы выпуска", model.Cars.Select(c => (string?)c.Years()).ToList()),
        ]);

        foreach (var section in new[] { summary }.Concat(model.Specs).Concat(model.Options))
        {
            foreach (var row in section.Rows)
            {
                var cells = new List<string> { section.Name, row.Label };
                cells.AddRange(row.Values.Select(v => v ?? "—"));
                AppendCsvRow(sb, cells);
            }
        }

        var bom = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(sb.ToString());
        var bytes = new byte[bom.Length + body.Length];
        bom.CopyTo(bytes, 0);
        body.CopyTo(bytes, bom.Length);
        return File(bytes, "text/csv; charset=utf-8", $"compare-{DateTime.Now:yyyy-MM-dd}.csv");
    }

    [HttpGet("/compare/export/json")]
    public async Task<IActionResult> ExportJson(string? ids)
    {
        var model = await queries.CompareAsync(ParseIds(ids));
        if (model.Cars.Count == 0) return NotFound();

        var payload = new
        {
            Cars = model.Cars.Select(c => new
            {
                c.Id,
                Title = $"{c.Title()} {c.Configuration.Generation.Name}".Trim(),
                Version = c.Version(),
                Body = c.Configuration.Name,
                Years = c.Years(),
                Price = c.Price(),
            }),
            Specs = model.Specs.Select(s => new
            {
                s.Name,
                Rows = s.Rows.Select(r => new { r.Label, r.SpecKey, r.Differs, r.Values }),
            }),
            Options = model.Options.Select(s => new
            {
                s.Name,
                Rows = s.Rows.Select(r => new { r.Label, r.Differs, r.Values }),
            }),
        };

        var json = JsonSerializer.SerializeToUtf8Bytes(payload, ExportJsonOptions);
        return File(json, "application/json; charset=utf-8", $"compare-{DateTime.Now:yyyy-MM-dd}.json");
    }

    private static string[] ParseIds(string? ids) =>
        (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);

    private static void AppendCsvRow(StringBuilder sb, IEnumerable<string> cells)
    {
        var first = true;
        foreach (var cell in cells)
        {
            if (!first) sb.Append(',');
            first = false;
            if (cell.Contains('"') || cell.Contains(',') || cell.Contains('\n') || cell.Contains('\r'))
                sb.Append('"').Append(cell.Replace("\"", "\"\"")).Append('"');
            else
                sb.Append(cell);
        }
        sb.AppendLine();
    }
}
