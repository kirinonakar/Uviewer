using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Uviewer.Services;

internal sealed class JsonFileStore<T>(string path, JsonTypeInfo<T> type, Predicate<T>? valid = null)
    where T : class
{
    internal T? Read()
    {
        using var gate = ExclusiveFileLock.Acquire(path + ".lock");
        return ReadCore();
    }

    internal void Save(T document) => Update(_ => document);

    internal T Update(Func<T?, T> edit)
    {
        using var gate = ExclusiveFileLock.Acquire(path + ".lock");
        // Validate even for whole-document saves so a corrupt primary cannot replace a good backup.
        var document = edit(ReadCore());
        if (valid != null && !valid(document)) throw new JsonException($"Invalid data for {path}");
        AtomicFileWriter.Write(path, output => JsonSerializer.Serialize(output, document, type));
        return document;
    }

    private T? ReadCore()
    {
        var current = TryRead(path);
        if (current != null) return current;

        var backup = TryRead(path + ".bak");
        if (backup != null)
        {
            // Copy the validated bytes, including any fields unknown to this version.
            using var input = File.OpenRead(path + ".bak");
            AtomicFileWriter.Write(path, output => input.CopyTo(output));
        }
        return backup;
    }

    private T? TryRead(string file)
    {
        try
        {
            using var input = File.OpenRead(file);
            var value = JsonSerializer.Deserialize(input, type);
            if (value == null || (valid != null && !valid(value)))
                throw new JsonException($"Invalid document in {file}");
            return value;
        }
        catch (FileNotFoundException) { return null; }
        catch (JsonException ex)
        {
            string bad = file + "." + Guid.NewGuid().ToString("N") + ".bad";
            File.Move(file, bad);
            System.Diagnostics.Debug.WriteLine($"Invalid JSON preserved at {bad}: {ex.Message}");
            return null;
        }
    }
}
