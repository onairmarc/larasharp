using System.ComponentModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Database.Internal;

internal static class MigrationPublisher
{
    public static Task PublishAsync(IServiceCollection services, string packageId, string projectDirectory) =>
        PublishAsync(services, packageId, projectDirectory,
            path => new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None));

    internal static async Task PublishAsync(IServiceCollection services, string packageId, string projectDirectory, Func<string, Stream> createFile)
    {
        ValidateComponent(packageId);
        if (packageId == "application")
            throw new ArgumentException("The application origin is reserved.");

        var project = Path.GetFullPath(projectDirectory);
        if (!Directory.Exists(project) || !Directory.EnumerateFiles(project, "*.csproj", SearchOption.TopDirectoryOnly).Any())
            throw new InvalidOperationException("The project directory must exist and contain a .csproj file.");

        CheckPath(project);
        var package = services.Where(item => item.ServiceType == typeof(MigrationPackageRegistration))
            .Select(item => item.ImplementationInstance as MigrationPackageRegistration)
            .SingleOrDefault(item => item?.PackageId == packageId)
            ?? throw new InvalidOperationException("The selected package has not been registered.");
        var registration = services.Where(item => item.ServiceType == typeof(MigrationSourceRegistration))
            .Select(item => item.ImplementationInstance as MigrationSourceRegistration)
            .SingleOrDefault(item => item?.PackageId == packageId)
            ?? throw new InvalidOperationException("The selected package has no migration sources.");

        var directory = Path.Combine(project, "Migrations", "Packages", packageId);
        CheckPath(directory);
        var packageVersions = package.MigrationTypes
            .Select(type => type.GetCustomAttribute<MigrationVersionAttribute>())
            .OfType<MigrationVersionAttribute>()
            .ToArray();
        if (packageVersions.GroupBy(metadata => metadata.Version).Any(group => group.Count() > 1) ||
            packageVersions.GroupBy(metadata => metadata.MigrationId).Any(group => group.Count() > 1))
            throw new InvalidOperationException("The package has conflicting migration identities.");

        var outputs = new List<(string Path, byte[] Bytes)>();
        foreach (var source in registration.Sources)
        {
            ValidateComponent(source.MigrationId);
            if (!packageVersions.Any(metadata => metadata.Version == source.Version && metadata.MigrationId == source.MigrationId))
                throw new InvalidOperationException($"Migration source {source.Version}/{source.MigrationId} does not match the package.");

            var path = Path.Combine(directory, $"{source.Version}_{source.MigrationId}.cs");
            CheckPath(path);
            CheckOutputPath(path);

            var input = source.ResourceAssembly.GetManifestResourceStream(source.ResourceName)
                ?? throw new InvalidOperationException("A migration source resource is missing.");
            using var buffer = new MemoryStream();
            await UseStreamAsync(input, stream => stream.CopyToAsync(buffer));
            var bytes = buffer.ToArray();
            _ = new UTF8Encoding(false, true).GetString(bytes);
            outputs.Add((path, bytes));
        }

        var created = new List<string>();
        try
        {
            var directories = new[]
            {
                Path.Combine(project, "Migrations"),
                Path.Combine(project, "Migrations", "Packages"),
                directory
            };

            foreach (var part in directories)
            {
                if (Directory.Exists(part))
                    continue;

                Directory.CreateDirectory(part);
                created.Add(part);
                Console.WriteLine($"Created: {part}");
            }

            foreach (var output in outputs)
            {
                if (File.Exists(output.Path))
                {
                    CheckOutputPath(output.Path);
                    Console.WriteLine($"Skipped: {output.Path}");
                    continue;
                }

                var file = createFile(output.Path);
                created.Add(output.Path);
                await UseStreamAsync(file, async stream =>
                {
                    Console.WriteLine($"Created: {output.Path}");
                    await stream.WriteAsync(output.Bytes);
                    await stream.FlushAsync();
                });
            }
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"Publication failed. Created paths: {string.Join(", ", created)}", error);
        }
    }

    private static async Task UseStreamAsync(Stream stream, Func<Stream, Task> operation)
    {
        Exception? failure = null;
        try
        {
            await operation(stream);
        }
        catch (Exception error)
        {
            failure = error;
        }

        try
        {
            await stream.DisposeAsync();
        }
        catch (Exception error)
        {
            failure = failure is null ? error : new AggregateException(failure, error);
        }

        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void ValidateComponent(string component)
    {
        if (!MigrationServiceCollectionExtensions.IsValidId(component) ||
            component is "." or ".." || component.EndsWith('.'))
            throw new ArgumentException("Invalid publication path component.");

        var name = component.Split('.')[0];
        var numberedDevice = name.Length == 4 && name[3] is >= '1' and <= '9' &&
                             name[..3] is "com" or "lpt";
        if (name is "con" or "prn" or "aux" or "nul" || numberedDevice)
            throw new ArgumentException("Reserved publication path component.");
    }

    private static void CheckPath(string path)
    {
        var current = Path.GetPathRoot(path)!;
        foreach (var part in path[current.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (part.Length == 0)
                continue;

            current = Path.Combine(current, part);
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Publication paths cannot contain symbolic links or reparse points.");
            }
            catch (FileNotFoundException)
            {
            }
            catch (DirectoryNotFoundException)
            {
            }
        }
    }

    private static void CheckOutputPath(string path)
    {
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (FileNotFoundException)
        {
            return;
        }
        catch (DirectoryNotFoundException)
        {
            return;
        }

        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
            throw new InvalidOperationException("An existing migration output must be a regular file.");

        if (OperatingSystem.IsWindows())
            return;

        if (LStat(path, out var status) != 0)
            throw new IOException("Failed to inspect an existing migration output.", new Win32Exception(Marshal.GetLastPInvokeError()));

        const int fileTypeMask = 0xF000;
        const int regularFile = 0x8000;
        if ((status.Mode & fileTypeMask) != regularFile)
            throw new InvalidOperationException("An existing migration output must be a regular file.");
    }

    // System.Native uses a fixed platform-independent FileStatus layout for its lstat shim.
    [StructLayout(LayoutKind.Explicit, Size = 120)]
    private struct UnixFileStatus
    {
        [FieldOffset(4)]
        public int Mode;
    }

    [DllImport("System.Native", EntryPoint = "SystemNative_LStat", SetLastError = true)]
    private static extern int LStat([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out UnixFileStatus status);
}
