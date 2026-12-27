using System.Text.Encodings.Web;
using System.Text.Json;
using CarCatalog.Models;
using CarCatalog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CarCatalog.Controllers;

public class CarsController(CatalogQueries queries) : Controller
{
    private static readonly JsonSerializerOptions ExportJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
    };

    [HttpGet("/")]
    public async Task<IActionResult> Index(CatalogFilter filter) => View(await queries.SearchAsync(filter));

    [HttpGet("/cars/export")]
    public async Task<IActionResult> Export(CatalogFilter filter, CancellationToken ct)
    {
        var data = await queries.ExportAsync(filter, ct);
        var json = JsonSerializer.SerializeToUtf8Bytes(data, ExportJsonOptions);
        return File(json, "application/json; charset=utf-8", $"cars-{DateTime.Now:yyyy-MM-dd}.json");
    }

    [HttpGet("/cars/{id}")]
    public async Task<IActionResult> Details(string id)
    {
        var car = await queries.GetCarAsync(id);
        if (car is not null) return View(car);
        Response.StatusCode = StatusCodes.Status404NotFound;
        return View("NotFound");
    }
}
