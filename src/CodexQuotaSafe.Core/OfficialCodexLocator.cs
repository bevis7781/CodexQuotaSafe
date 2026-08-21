using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;

namespace CodexQuotaSafe.Core;

public static class OfficialCodexLocator
{
    private const string ExpectedPublisher = "OpenAI OpCo, LLC";
    public const string BundledCliFileName = "codex-cli.exe";
    public const string BundledCliVersion = "0.146.0";
    public const string BundledCliSha256 = "BC343BA420DC2E2E9F59E6FC5E5BF0AAE1CD8C771FC319665241FC9C0271FDDB";
    private const string PackageRegistryPath =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    public static string Resolve(IReadOnlyDictionary<string, string>? environment = null)
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, BundledCliFileName);
        if (IsTrustedBundledCli(bundled))
        {
            return bundled;
        }

        if (File.Exists(bundled))
        {
            throw new InvalidDataException(
                $"随附的官方 Codex CLI 未通过安全校验。请重新解压完整便携包，不要单独替换 {BundledCliFileName}。");
        }

        if (IsDesktopPackageInstalled())
        {
            throw new FileNotFoundException(
                $"检测到 Codex Desktop，但其内部 CLI 受 Microsoft Store 包保护，外部工具无法启动。请使用包含 {BundledCliFileName} 的完整便携包。");
        }

        throw new FileNotFoundException(
            $"缺少经过固定哈希验证的官方 Codex CLI。请重新解压完整便携包，确保 {BundledCliFileName} 与主程序位于同一目录。");
    }

    public static bool IsTrustedBundledCli(string path)
    {
        try
        {
            var fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath)
                || !string.Equals(Path.GetFileName(fullPath), BundledCliFileName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            using var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 1024 * 1024,
                FileOptions.SequentialScan);
            var actualHash = Convert.ToHexString(SHA256.HashData(stream));
            if (!string.Equals(actualHash, BundledCliSha256, StringComparison.Ordinal))
            {
                return false;
            }

#pragma warning disable SYSLIB0057
            using var certificate = X509Certificate.CreateFromSignedFile(fullPath);
#pragma warning restore SYSLIB0057
            return certificate.Subject.Contains(ExpectedPublisher, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is
            ArgumentException or
            NotSupportedException or
            PathTooLongException or
            IOException or
            UnauthorizedAccessException or
            System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }

    private static bool IsDesktopPackageInstalled()
    {
        try
        {
            using var packages = Registry.CurrentUser.OpenSubKey(PackageRegistryPath, writable: false);
            return packages?.GetSubKeyNames().Any(name =>
                name.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase)) is true;
        }
        catch (System.Security.SecurityException)
        {
            return false;
        }
    }
}
