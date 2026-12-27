using CarCatalog.Models;
using CarCatalog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CarCatalog.Controllers;

public class ModelsController(CatalogQueries queries) : Controller
{
    [HttpGet("/models")]
    public async Task<IActionResult> Index(ModelFilter filter) => View(await queries.ListModelsAsync(filter));
}
