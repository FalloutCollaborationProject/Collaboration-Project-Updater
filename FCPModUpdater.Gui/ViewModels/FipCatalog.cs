using System.Text.Json;
using System.Text.Json.Serialization;

namespace FCPModUpdater.Gui.ViewModels;

public sealed record WorkshopModule(string Name, string Description, long WorkshopId);

public sealed record FipCatalog(string Label, string Title, string Introduction, long CollectionId, WorkshopModule[] Modules)
{
    public static FipCatalog Load()
    {
        using var stream = typeof(FipCatalog).Assembly.GetManifestResourceStream("Fip.json")!;
        return JsonSerializer.Deserialize(stream, FipJsonContext.Default.FipCatalog)!;
    }
}

[JsonSerializable(typeof(FipCatalog))]
internal partial class FipJsonContext : JsonSerializerContext;
