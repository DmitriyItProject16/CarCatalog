namespace CarCatalog.Models;

public class Mark
{
    public required string Id { get; set; }
    public string Name { get; set; } = "";
    public string? CyrillicName { get; set; }
    public string? Country { get; set; }
    public List<CarModel> Models { get; set; } = [];
}

public class CarModel
{
    public required string Id { get; set; }
    public string MarkId { get; set; } = "";
    public Mark Mark { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? CyrillicName { get; set; }
    public string? Class { get; set; }
    public int? YearFrom { get; set; }
    public int? YearTo { get; set; }
    public List<Generation> Generations { get; set; } = [];
}

public class Generation
{
    public required string Id { get; set; }
    public string ModelId { get; set; } = "";
    public CarModel Model { get; set; } = null!;
    public string? Name { get; set; }
    public int? YearFrom { get; set; }
    public int? YearTo { get; set; }
    public List<Configuration> Configurations { get; set; } = [];
}

public class Configuration
{
    public required string Id { get; set; }
    public string GenerationId { get; set; } = "";
    public Generation Generation { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? BodyType { get; set; }
    public List<Car> Cars { get; set; } = [];
}

/// <summary>Модификация: конкретная версия авто, которую просматривают и сравнивают.</summary>
public class Car
{
    public required string Id { get; set; }
    public string ConfigurationId { get; set; } = "";
    public Configuration Configuration { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? TrimName { get; set; }
    public int? PriceFrom { get; set; }
    public int? PriceTo { get; set; }

    // Копии значений из SpecsJson для фильтров и сортировки.
    public string? EngineType { get; set; }
    public string? Transmission { get; set; }
    public string? Drive { get; set; }
    public int? Power { get; set; }
    public double? Acceleration { get; set; }
    public string SearchText { get; set; } = "";

    public string SpecsJson { get; set; } = "{}";
    public string OptionsJson { get; set; } = "[]";
}
