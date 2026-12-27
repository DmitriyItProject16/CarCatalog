using System.Text.Json;

namespace CarCatalog.Services;

/// <summary>Запись верхнего уровня: марка с моделями либо отдельная модель, если задан mark_id или generations.</summary>
public record EntryDto(
    string? Id,
    string? Name,
    string? CyrillicName,
    string? Country,
    List<ModelDto>? Models,
    string? MarkId,
    string? ModelId,
    string? Class,
    int? YearFrom,
    int? YearTo,
    List<GenerationDto>? Generations);

/// <summary>Файл-объект: список записей внутри data либо одна запись.</summary>
public record EnvelopeDto(List<EntryDto>? Data);

public record ExportMarkDto(
    string Id,
    string Name,
    string? CyrillicName,
    string? Country,
    List<ModelDto> Models);

public record ModelDto(
    string? Id,
    string? Name,
    string? CyrillicName,
    string? Class,
    int? YearFrom,
    int? YearTo,
    List<GenerationDto>? Generations);

public record GenerationDto(string? Id, string? Name, int? YearFrom, int? YearTo, List<ConfigurationDto>? Configurations);

public record ConfigurationDto(string? Id, string? Name, string? BodyType, List<ModificationDto>? Modifications);

public record ModificationDto(
    string? ComplectationId,
    string? Name,
    string? GroupName,
    int? OffersPriceFrom,
    int? OffersPriceTo,
    List<string>? Options,
    Dictionary<string, JsonElement>? Specifications);
