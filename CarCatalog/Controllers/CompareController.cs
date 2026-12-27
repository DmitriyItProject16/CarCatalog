using CarCatalog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CarCatalog.Controllers;

public class CompareController(CatalogQueries queries) : Controller
{
    [HttpGet("/compare")]
    public async Task<IActionResult> Index(string? ids) =>
        View(await queries.CompareAsync((ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)));
}
