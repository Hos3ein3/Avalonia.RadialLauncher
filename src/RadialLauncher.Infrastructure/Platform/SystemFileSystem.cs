using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class SystemFileSystem : IFileSystem
{
    public bool FileExists(string path) => File.Exists(path);
    public bool DirectoryExists(string path) => Directory.Exists(path);
    public void CreateDirectory(string path) => Directory.CreateDirectory(path);
    public string ReadAllText(string path) => File.ReadAllText(path);
    public void WriteAllText(string path, string content) => File.WriteAllText(path, content);
    public void CopyFile(string sourcePath, string destinationPath, bool overwrite = true) => File.Copy(sourcePath, destinationPath, overwrite);
    public void DeleteFile(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }
    public string? GetEnvironmentVariable(string name) => Environment.GetEnvironmentVariable(name);
    public string GetUserHomeDirectory() => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
}
