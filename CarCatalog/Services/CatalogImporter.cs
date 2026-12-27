using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CarCatalog.Data;
using CarCatalog.Models;
using Microsoft.EntityFrameworkCore;

namespace CarCatalog.Services;

public class ImportException(string message, Exception? inner = null) : Exception(message, inner);

public record ImportResult(int Marks, int NewMarks, int Models, int NewModels, int Added, int Updated, int Unchanged)
{
    public bool HasCars => Added + Updated + Unchanged > 0;
}

/// <summary>
/// Загружает из JSON список марок и моделей и характеристики авто, вместе или по отдельности.
/// Массив читается потоком по одной записи, весь импорт идёт в одной транзакции.
/// Записи с известными id обновляются; отсутствующие в файле записи и поля остаются как были.
/// </summary>
public class CatalogImporter(CatalogDbContext db)
{
    private static readonly SemaphoreSlim ImportLock = new(1, 1);

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task<ImportResult> ImportAsync(Stream json, CancellationToken ct = default)
    {
        await ImportLock.WaitAsync(ct);
        try
        {
            return await ImportCoreAsync(json, ct);
        }
        finally
        {
            ImportLock.Release();
        }
    }

    private async Task<ImportResult> ImportCoreAsync(Stream json, CancellationToken ct)
    {
        int newMarks = 0, newModels = 0, added = 0, updated = 0, unchanged = 0;
        var markIds = new HashSet<string>();
        var modelIds = new HashSet<string>();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await foreach (var dto in ReadEntriesAsync(json, ct))
            {
                var touched = new HashSet<string>();
                if (dto.Generations is not null || (dto.MarkId is not null && dto.ModelId is null))
                {
                    var model = await UpsertSingleModelAsync(dto, touched, ct);
                    markIds.Add(model.MarkId);
                    modelIds.Add(model.Id);
                }
                else if (dto.ModelId is null && (dto.Models is not null || dto.Name is not null))
                {
                    await UpsertMarkAsync(dto, touched, ct);
                    markIds.Add(dto.Id!);
                    modelIds.UnionWith((dto.Models ?? []).Select(m => m.Id!));
                }
                else
                {
                    throw new ImportException($"Запись «{dto.Id}» не похожа ни на марку, ни на модель: в ней нет ни models, ни generations.");
                }

                db.ChangeTracker.DetectChanges();
                newMarks += db.ChangeTracker.Entries<Mark>().Count(e => e.State == EntityState.Added);
                newModels += db.ChangeTracker.Entries<CarModel>().Count(e => e.State == EntityState.Added);
                foreach (var entry in db.ChangeTracker.Entries<Car>().Where(e => touched.Contains(e.Entity.Id)))
                {
                    if (entry.State == EntityState.Added) added++;
                    else if (entry.State == EntityState.Modified) updated++;
                    else unchanged++;
                }

                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }
        }
        catch (JsonException e)
        {
            var where = e.Path is { Length: > 1 } ? $" Место в файле: {e.Path}." : "";
            throw new ImportException("Файл не удалось прочитать: это не JSON или его структура отличается от ожидаемой." + where, e);
        }
        catch (DbUpdateException e)
        {
            throw new ImportException("Не удалось сохранить данные: один и тот же id относится к разным маркам.", e);
        }

        if (markIds.Count == 0)
            throw new ImportException("В файле нет ни одной марки или модели.");

        await transaction.CommitAsync(ct);
        return new ImportResult(markIds.Count, newMarks, modelIds.Count, newModels, added, updated, unchanged);
    }

    private static async IAsyncEnumerable<EntryDto> ReadEntriesAsync(Stream file, [EnumeratorCancellation] CancellationToken ct)
    {
        var (isUtf8, isArray) = await InspectAsync(file, ct);
        await using var json = isUtf8
            ? file
            : Encoding.CreateTranscodingStream(file, CodePagesEncodingProvider.Instance.GetEncoding(1251)!, Encoding.UTF8, leaveOpen: true);

        if (isArray)
        {
            await foreach (var entry in JsonSerializer.DeserializeAsyncEnumerable<EntryDto>(json, ReadOptions, ct))
                if (entry is not null) yield return entry;
            yield break;
        }

        using var document = await JsonDocument.ParseAsync(json, new JsonDocumentOptions { AllowTrailingCommas = true }, ct);
        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out _))
        {
            foreach (var entry in root.Deserialize<EnvelopeDto>(ReadOptions)!.Data ?? [])
                yield return entry;
        }
        else if (root.Deserialize<EntryDto>(ReadOptions) is { } single && single != new EntryDto(null, null, null, null, null, null, null, null, null, null, null))
        {
            yield return single;
        }
    }

    /// <summary>Файлы с кириллицей бывают в Windows-1251: это видно по байтам, недопустимым в UTF-8.</summary>
    private static async Task<(bool IsUtf8, bool IsArray)> InspectAsync(Stream file, CancellationToken ct)
    {
        var decoder = new UTF8Encoding(false, throwOnInvalidBytes: true).GetDecoder();
        var bytes = new byte[81920];
        var chars = new char[bytes.Length + 1];
        char first = default;
        var isUtf8 = true;
        try
        {
            int read;
            while ((read = await file.ReadAsync(bytes, ct)) > 0)
            {
                if (first == default)
                    first = (char)bytes.Take(read).FirstOrDefault(b => b is not (0xEF or 0xBB or 0xBF or 0x20 or 0x09 or 0x0A or 0x0D));
                decoder.GetChars(bytes, 0, read, chars, 0);
            }
            decoder.GetChars(bytes, 0, 0, chars, 0, flush: true);
        }
        catch (DecoderFallbackException)
        {
            isUtf8 = false;
        }
        file.Position = 0;
        return (isUtf8, first == '[');
    }

    private async Task UpsertMarkAsync(EntryDto dto, HashSet<string> touched, CancellationToken ct)
    {
        var markId = Require(dto.Id, "марки", dto.Name);
        await db.Models.Where(m => m.MarkId == markId).LoadAsync(ct);
        await db.Cars
            .Include(c => c.Configuration.Generation)
            .Where(c => c.Configuration.Generation.Model.MarkId == markId)
            .LoadAsync(ct);

        var mark = await FindOrAddAsync(markId, () => new Mark { Id = markId, Name = markId }, ct);
        mark.Name = dto.Name ?? mark.Name;
        mark.CyrillicName = dto.CyrillicName ?? mark.CyrillicName;
        mark.Country = dto.Country ?? mark.Country;

        foreach (var m in dto.Models ?? [])
            await UpsertModelAsync(mark, m, touched, ct);

        RefreshSearchText();
    }

    private async Task<CarModel> UpsertSingleModelAsync(EntryDto dto, HashSet<string> touched, CancellationToken ct)
    {
        var modelId = Require(dto.ModelId ?? dto.Id, "модели", dto.Name);
        await db.Cars
            .Include(c => c.Configuration.Generation)
            .Where(c => c.Configuration.Generation.ModelId == modelId)
            .LoadAsync(ct);

        var markId = (await db.Models.FindAsync([modelId], ct))?.MarkId ?? dto.MarkId;
        var mark = markId is null ? null : await db.Marks.FindAsync([markId], ct);
        if (mark is null)
            throw new ImportException($"Модель «{modelId}» не найдена в каталоге. Сначала загрузите список марок и моделей.");

        var model = await UpsertModelAsync(mark,
            new ModelDto(modelId, dto.Name, dto.CyrillicName, dto.Class, dto.YearFrom, dto.YearTo, dto.Generations), touched, ct);
        RefreshSearchText();
        return model;
    }

    private async Task<CarModel> UpsertModelAsync(Mark mark, ModelDto m, HashSet<string> touched, CancellationToken ct)
    {
        var modelId = Require(m.Id, "модели", $"{mark.Name} {m.Name}");
        var model = await FindOrAddAsync(modelId, () => new CarModel { Id = modelId, Name = modelId }, ct);
        model.MarkId = mark.Id;
        model.Name = m.Name ?? model.Name;
        model.CyrillicName = m.CyrillicName ?? model.CyrillicName;
        model.Class = m.Class ?? model.Class;
        model.YearFrom = m.YearFrom ?? model.YearFrom;
        model.YearTo = m.YearTo ?? model.YearTo;

        foreach (var g in m.Generations ?? [])
        {
            var generationId = Require(g.Id, "поколения", $"{mark.Name} {model.Name}");
            var generation = await FindOrAddAsync(generationId, () => new Generation { Id = generationId }, ct);
            generation.ModelId = modelId;
            generation.Name = g.Name;
            generation.YearFrom = g.YearFrom;
            generation.YearTo = g.YearTo;

            foreach (var c in g.Configurations ?? [])
            {
                var configurationId = Require(c.Id, "кузова", $"{mark.Name} {model.Name}");
                var configuration = await FindOrAddAsync(configurationId, () => new Configuration { Id = configurationId }, ct);
                configuration.GenerationId = generationId;
                configuration.Name = c.Name ?? "";
                configuration.BodyType = c.BodyType;

                foreach (var x in c.Modifications ?? [])
                {
                    var carId = Require(x.ComplectationId, "модификации", $"{mark.Name} {model.Name} {x.Name}");
                    var car = await FindOrAddAsync(carId, () => new Car { Id = carId }, ct);
                    car.ConfigurationId = configurationId;
                    Fill(car, x);
                    touched.Add(carId);
                }
            }
        }

        return model;
    }

    /// <summary>Названия марки и модели могли смениться, поэтому строка поиска обновляется у всех загруженных авто.</summary>
    private void RefreshSearchText()
    {
        db.ChangeTracker.DetectChanges();
        foreach (var car in db.Cars.Local)
        {
            var generation = car.Configuration.Generation;
            var model = generation.Model;
            car.SearchText = string.Join(' ', new[]
            {
                model.Mark.Name, model.Mark.CyrillicName, model.Name, model.CyrillicName,
                generation.Name, car.Configuration.Name, car.Name, car.TrimName,
            }.Where(s => !string.IsNullOrWhiteSpace(s))).ToLowerInvariant();
        }
    }

    private static void Fill(Car car, ModificationDto x)
    {
        var specs = (x.Specifications ?? []).Where(p => p.Value.ValueKind is not JsonValueKind.Null)
            .ToDictionary(p => p.Key, p => p.Value);

        car.Name = x.Name ?? car.Id;
        car.TrimName = string.IsNullOrWhiteSpace(x.GroupName) ? null : x.GroupName;
        car.PriceFrom = x.OffersPriceFrom;
        car.PriceTo = x.OffersPriceTo;
        car.EngineType = Text(specs, "engine_type");
        car.Transmission = Text(specs, "transmission");
        car.Drive = Text(specs, "gear_type");
        car.Power = (int?)Number(specs, "power");
        car.Acceleration = Number(specs, "acceleration");
        car.SpecsJson = JsonSerializer.Serialize(specs, WriteOptions);
        car.OptionsJson = JsonSerializer.Serialize((x.Options ?? []).Distinct(), WriteOptions);
    }

    private async Task<T> FindOrAddAsync<T>(string id, Func<T> create, CancellationToken ct) where T : class
    {
        var existing = await db.Set<T>().FindAsync([id], ct);
        if (existing is not null) return existing;
        var entity = create();
        db.Add(entity);
        return entity;
    }

    private static string Require(string? id, string what, string? near) =>
        !string.IsNullOrWhiteSpace(id) ? id : throw new ImportException($"У {what} не указан id: {near?.Trim()}.");

    private static string? Text(Dictionary<string, JsonElement> specs, string key) =>
        specs.TryGetValue(key, out var v) && v.ToString() is { Length: > 0 } s ? s : null;

    private static double? Number(Dictionary<string, JsonElement> specs, string key) =>
        double.TryParse(Text(specs, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;
}
