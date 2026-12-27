using CarCatalog.Models;
using CarCatalog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CarCatalog.Controllers;

public class CarsController(CatalogQueries queries) : Controller
{
    [HttpGet("/")]
    public async Task<IActionResult> Index(CatalogFilter filter) => View(await queries.SearchAsync(filter));

    [HttpGet("/cars/{id}")]
    public async Task<IActionResult> Details(string id)
    {
        var car = await queries.GetCarAsync(id);
        if (car is not null) return View(car);
        Response.StatusCode = StatusCodes.Status404NotFound;
        return View("NotFound");
    }
}
