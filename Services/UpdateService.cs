using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ControlGastosDiarios.Data;

namespace ControlGastosDiarios.Services
{
    public class UpdateInfo
    {
        public bool IsUpdateAvailable { get; set; }
        public string CurrentVersionText { get; set; } = string.Empty;
        public string LatestVersionText { get; set; } = string.Empty;
        public string ReleaseNotes { get; set; } = string.Empty;
        public string DownloadUrl { get; set; } = string.Empty;
        public string AssetName { get; set; } = string.Empty;
    }

    public class UpdateService
    {
        public const string RepoOwner = "x0d3x";
        public const string RepoName = "control-gastos-diarios";

        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(10)
            };
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ControlGastosDiarios", "1.0"));
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue
            {
                NoCache = true,
                NoStore = true
            };
            return client;
        }

        public static Version GetCurrentVersion()
        {
            var raw = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(2, 7, 1);
            return NormalizeVersion(raw);
        }

        public static string GetCurrentVersionString()
        {
            var v = GetCurrentVersion();
            return $"{v.Major}.{v.Minor}.{v.Build}";
        }

        private static Version NormalizeVersion(Version v)
        {
            int major = Math.Max(0, v.Major);
            int minor = Math.Max(0, v.Minor);
            int build = v.Build >= 0 ? v.Build : 0;
            return new Version(major, minor, build);
        }

        private static bool TryParseTagVersion(string? tag, out Version version)
        {
            version = new Version(0, 0, 0);
            if (string.IsNullOrWhiteSpace(tag))
                return false;

            string cleaned = tag.Trim();
            if (cleaned.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                cleaned = cleaned.Substring(1).Trim();

            int dashIdx = cleaned.IndexOf('-');
            if (dashIdx > 0)
                cleaned = cleaned.Substring(0, dashIdx);

            if (!cleaned.Contains('.'))
                cleaned += ".0.0";
            else if (cleaned.Split('.').Length == 2)
                cleaned += ".0";

            if (Version.TryParse(cleaned, out var parsed))
            {
                version = NormalizeVersion(parsed);
                return true;
            }

            return false;
        }

        public async Task<UpdateInfo> CheckForUpdatesAsync()
        {
            Version current = GetCurrentVersion();
            string currentText = GetCurrentVersionString();

            // Cache-busting timestamp ensures newly published GitHub Releases are detected immediately when the client presses the button
            long ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest?t={ts}";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };

            using var response = await Http.SendAsync(request);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new UpdateInfo
                {
                    IsUpdateAvailable = false,
                    CurrentVersionText = currentText,
                    LatestVersionText = currentText
                };
            }

            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out var tagProp) ? (tagProp.GetString() ?? string.Empty) : string.Empty;
            string body = root.TryGetProperty("body", out var bodyProp) ? (bodyProp.GetString() ?? string.Empty) : string.Empty;

            if (!TryParseTagVersion(tagName, out Version latest))
            {
                return new UpdateInfo
                {
                    IsUpdateAvailable = false,
                    CurrentVersionText = currentText,
                    LatestVersionText = currentText
                };
            }

            string latestText = $"{latest.Major}.{latest.Minor}.{latest.Build}";
            string downloadUrl = string.Empty;
            string assetName = string.Empty;

            if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsProp.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nProp) ? (nProp.GetString() ?? string.Empty) : string.Empty;
                    string dl = asset.TryGetProperty("browser_download_url", out var dProp) ? (dProp.GetString() ?? string.Empty) : string.Empty;

                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(dl))
                    {
                        assetName = name;
                        downloadUrl = dl;
                        break;
                    }
                }
            }

            bool updateAvailable = latest > current && !string.IsNullOrWhiteSpace(downloadUrl);

            return new UpdateInfo
            {
                IsUpdateAvailable = updateAvailable,
                CurrentVersionText = currentText,
                LatestVersionText = latestText,
                ReleaseNotes = body.Trim(),
                DownloadUrl = downloadUrl,
                AssetName = assetName
            };
        }

        public async Task DownloadAndApplyUpdateAsync(UpdateInfo updateInfo, IProgress<int>? percentProgress = null)
        {
            if (string.IsNullOrWhiteSpace(updateInfo.DownloadUrl))
                throw new InvalidOperationException("No se encontró el instalador en la versión publicada.");

            // 1. Respaldo preventivo automático de la base de datos local del cliente antes de actualizar
            await DbContext.BackupDatabaseAsync("pre_actualizacion");

            // 2. Descargar el nuevo instalador desde GitHub Releases a carpeta temporal del cliente
            string tempDir = Path.Combine(Path.GetTempPath(), "ControlGastosDiarios_Update");
            if (!Directory.Exists(tempDir))
                Directory.CreateDirectory(tempDir);

            string safeFileName = string.IsNullOrWhiteSpace(updateInfo.AssetName)
                ? $"Instalador_Control_Gastos_Diarios_{updateInfo.LatestVersionText}.exe"
                : $"{Path.GetFileNameWithoutExtension(updateInfo.AssetName)}_{updateInfo.LatestVersionText}.exe";

            string installerPath = Path.Combine(tempDir, safeFileName);
            if (File.Exists(installerPath))
                File.Delete(installerPath);

            using (var response = await Http.GetAsync(updateInfo.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                long? totalBytes = response.Content.Headers.ContentLength;

                using var contentStream = await response.Content.ReadAsStreamAsync();
                using var fileStream = new FileStream(installerPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

                byte[] buffer = new byte[81920];
                long totalRead = 0;
                int bytesRead;
                int lastReported = -1;

                while ((bytesRead = await contentStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                {
                    await fileStream.WriteAsync(buffer, 0, bytesRead);
                    totalRead += bytesRead;

                    if (totalBytes.HasValue && totalBytes.Value > 0)
                    {
                        int percent = (int)Math.Clamp((totalRead * 100L) / totalBytes.Value, 0, 100);
                        if (percent != lastReported)
                        {
                            lastReported = percent;
                            percentProgress?.Report(percent);
                        }
                    }
                }
            }

            var fileInfo = new FileInfo(installerPath);
            if (!fileInfo.Exists || fileInfo.Length < 100_000)
                throw new IOException("El instalador descargado está incompleto o dañado.");

            // 3. Script autónomo de Windows PowerShell (incluido de fábrica en todo Windows 10/11):
            //    Espera a que el proceso actual (PID) cierre por completo y libere sus librerías,
            //    ejecuta el nuevo instalador silenciosamente y vuelve a abrir la aplicación actualizada.
            int currentPid = Process.GetCurrentProcess().Id;
            string installedExePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Control de Gastos Diarios",
                "ControlGastosDiarios.exe");

            string currentExePath = Environment.ProcessPath ?? installedExePath;
            string ps1Path = Path.Combine(tempDir, "aplicar_actualizacion.ps1");

            string escapedInstaller = installerPath.Replace("'", "''");
            string escapedInstalledExe = installedExePath.Replace("'", "''");
            string escapedCurrentExe = currentExePath.Replace("'", "''");

            var psScript = new StringBuilder();
            psScript.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
            psScript.AppendLine($"Wait-Process -Id {currentPid} -Timeout 20");
            psScript.AppendLine("Start-Sleep -Milliseconds 800");
            psScript.AppendLine($"Start-Process -FilePath '{escapedInstaller}' -ArgumentList '/SILENT','/SP-','/SUPPRESSMSGBOXES','/CLOSEAPPLICATIONS','/NORESTART' -Wait");
            psScript.AppendLine("Start-Sleep -Milliseconds 500");
            psScript.AppendLine($"if (Test-Path -LiteralPath '{escapedInstalledExe}') {{");
            psScript.AppendLine($"    Start-Process -FilePath '{escapedInstalledExe}'");
            psScript.AppendLine("} elseif (Test-Path -LiteralPath '{escapedCurrentExe}') {");
            psScript.AppendLine($"    Start-Process -FilePath '{escapedCurrentExe}'");
            psScript.AppendLine("}");
            psScript.AppendLine($"Remove-Item -LiteralPath '{escapedInstaller}' -Force");
            psScript.AppendLine("Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force");

            await File.WriteAllTextAsync(ps1Path, psScript.ToString(), new UTF8Encoding(true));

            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{ps1Path}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                WorkingDirectory = tempDir
            });

            System.Windows.Application.Current.Shutdown();
        }
    }
}
