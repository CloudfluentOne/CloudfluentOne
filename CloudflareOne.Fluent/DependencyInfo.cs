using System.Text.Json;

namespace CloudflareOne_Fluent;

public record DependencyInfo(string Name, string Author, string Version, Uri Website)
{
    public string Label => $"{Name} ({Author})";
    public static IReadOnlyList<DependencyInfo> ReadInstalled()
    {
        var result = new List<DependencyInfo> { new(".NET", "Microsoft", Environment.Version.ToString(), new Uri("https://github.com/dotnet/runtime")) };
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Dependencies.json");
        if (!File.Exists(path)) return result;
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var item in json.RootElement.EnumerateArray())
            result.Add(new(item.GetProperty("name").GetString()!, item.GetProperty("author").GetString()!, item.GetProperty("version").GetString()!, new Uri(item.GetProperty("url").GetString()!)));
        return result;
    }
}
