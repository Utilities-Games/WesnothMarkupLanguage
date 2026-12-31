namespace PackageSmoke.Modern;

using WesnothMarkupLanguage;

public static class Consumer
{
    public static string RoundTrip(string text) => WmlWriter.Write(WmlParser.Parse(text));

    public static WmlPreprocessorOptions ForAddOn(string data, string id, string directory)
    {
        var resolver = new FileSystemWmlSourceResolver(data);
        resolver.RegisterAddOn(id, directory);
        var options = new WmlPreprocessorOptions { SourceResolver = resolver };
        options.SetWesnothVersion("1.18.8");
        return options;
    }
}
