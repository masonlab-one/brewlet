namespace Brewlet.Tool;

/// <summary>Build and push: stage, describe, then hand every OCI step to the brewlet CLI.</summary>
internal static class Producer
{
    public static int Build(BuildRequest request, string executable, bool verbose, TextWriter log)
    {
        RequireImage(request.Image);
        foreach (var platform in request.Platforms)
        {
            BrewletCli.ValidatePlatform(platform);
        }

        var application = PublishOutput.Read(request.PublishDirectory, request.Entry);
        var launch = request.Launch is null ? null : LaunchDescriptor.Existing(request.Launch);
        RequireOutside(application.Directory, ".brewlet", "Run dotnet brewlet from outside the publish directory");
        RequireOutside(application.Directory, request.Store ?? BrewletCli.DefaultLayout(request.Image), "Choose a --store");
        if (request.Result is not null)
        {
            RequireOutside(application.Directory, request.Result, "Choose a --result");
        }

        var work = Directory.CreateDirectory(
            Path.Combine(".brewlet", "dotnet", "producer-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var layers = LayerStaging.Stage(application, work);
            launch ??= LaunchDescriptor.Write(application.EntryAssembly, request.Process, work);
            var arguments = BrewletCli.BuildArguments(
                request.Image, request.Store, request.Platforms, launch, layers, request.Result);
            return BrewletCli.Run(executable, arguments, verbose, log);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    public static int Push(string image, string? store, string? pushResult, bool insecure, string executable, bool verbose, TextWriter log)
    {
        RequireImage(image);
        var layout = store ?? BrewletCli.DefaultLayout(image);
        if (!File.Exists(Path.Combine(layout, "index.json")))
        {
            throw new ProducerException($"No Brewlet build in {layout}; run 'dotnet brewlet build {image}' first");
        }

        return BrewletCli.Run(executable, BrewletCli.PushArguments(image, store, pushResult, insecure), verbose, log);
    }

    /// <summary>
    /// Refuses an output inside the publish directory: it would be packaged, and the
    /// staging directory's random name would change the layer digests on every build.
    /// </summary>
    private static void RequireOutside(string publishDirectory, string path, string fix)
    {
        var full = Path.GetFullPath(path);
        var relative = Path.GetRelativePath(publishDirectory, full);
        var outside = relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relative);
        if (!outside)
        {
            throw new ProducerException($"{full} is inside the publish directory {publishDirectory}. {fix} outside it.");
        }
    }

    private static void RequireImage(string image)
    {
        if (string.IsNullOrWhiteSpace(image))
        {
            throw new ProducerException("An image reference is required");
        }
    }
}
