#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class ScadrykBuildMenu
{
    private const string CampaignSmokeProductName = "ScadrykUnity QA";
    public static void BuildWindowsAndCampaignSmoke()
    {
        BuildWindowsDemo();
        BuildCampaignSmokeTest();
    }

    [MenuItem("Scadryk/Build Windows demo")]
    public static void BuildWindowsDemo()
    {
        BuildWindowsPlayer(false);
        if (!Application.isBatchMode) EditorUtility.DisplayDialog("Scadryk", "Executável criado em Build/ScadrykDemo.exe", "OK");
    }

    [MenuItem("Scadryk/Build campaign smoke test")]
    public static void BuildCampaignSmokeTest() => BuildWindowsPlayer(true);

    private static void BuildWindowsPlayer(bool campaignSmoke)
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string playerName = campaignSmoke ? "ScadrykSmoke" : "ScadrykDemo";
        string outputDirectory = Path.Combine(projectRoot, campaignSmoke ? "BuildSmoke" : "Build");
        string transaction = Path.Combine(projectRoot, ".build-staging", System.Guid.NewGuid().ToString("N"));
        string candidate = Path.Combine(transaction, "candidate");
        string backup = Path.Combine(transaction, "previous");
        string sourceCommit = ReadGitOutput(projectRoot, "rev-parse --short=12 HEAD");
        string sourceStatus = ReadGitOutput(projectRoot,
            "status --porcelain --untracked-files=all -- . :!Assets/Resources/ScadrykArt/ScadrykTitleBackdrop.png.meta");

        Directory.CreateDirectory(candidate);
        try
        {
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/ScadrykDemo.unity" },
                locationPathName = Path.Combine(candidate, playerName + ".exe"),
                target = BuildTarget.StandaloneWindows64,
                options = campaignSmoke ? BuildOptions.Development : BuildOptions.None,
                extraScriptingDefines = campaignSmoke ? new[] { "SCADRYK_SMOKE" } : System.Array.Empty<string>()
            };
            string playableProductName = PlayerSettings.productName;
            BuildReport report;
            try
            {
                if (campaignSmoke) PlayerSettings.productName = CampaignSmokeProductName;
                report = BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                if (campaignSmoke) PlayerSettings.productName = playableProductName;
            }
            if (report == null || report.summary.result != BuildResult.Succeeded)
                throw new System.InvalidOperationException("Falha na build Windows de " + playerName + ". Consulte o log do Editor.");

            ValidateBuildFiles(candidate, playerName, campaignSmoke);
            WriteBuildInfo(candidate, sourceCommit, sourceStatus);
            PromoteBuild(candidate, outputDirectory, backup);
        }
        finally
        {
            // A failed rollback leaves its backup available for recovery.
            if (!Directory.Exists(backup) && Directory.Exists(transaction)) Directory.Delete(transaction, true);
        }
    }

    private static void ValidateBuildFiles(string candidate, string playerName, bool campaignSmoke)
    {
        string data = Path.Combine(candidate, playerName + "_Data");
        string appInfo = Path.Combine(data, "app.info");
        foreach (string file in new[] { Path.Combine(candidate, playerName + ".exe"), appInfo,
            Path.Combine(data, "Managed", "Assembly-CSharp.dll"), Path.Combine(data, "boot.config"),
            Path.Combine(data, "globalgamemanagers") })
            if (!File.Exists(file) || new FileInfo(file).Length == 0)
                throw new System.IO.InvalidDataException("A nova build não contém o arquivo esperado: " + file);
        if (!campaignSmoke) return;
        string[] profile = File.ReadAllLines(appInfo);
        if (profile.Length < 2 || profile[1] != CampaignSmokeProductName)
            throw new System.IO.InvalidDataException("A build de QA precisa usar o perfil separado " + CampaignSmokeProductName + ".");
    }

    private static void PromoteBuild(string candidate, string output, string backup)
    {
        if (Directory.Exists(output))
        {
            if ((File.GetAttributes(output) & FileAttributes.ReparsePoint) != 0 ||
                (!File.Exists(Path.Combine(output, "SCADRYK_BUILD_INFO.txt")) && Directory.GetFileSystemEntries(output).Length != 0))
                throw new System.IO.IOException("A pasta de saída não foi reconhecida como uma build gerada: " + output);
            Directory.Move(output, backup);
        }
        try
        {
            Directory.Move(candidate, output);
        }
        catch
        {
            if (Directory.Exists(backup) && !Directory.Exists(output)) Directory.Move(backup, output);
            throw;
        }
        if (Directory.Exists(backup)) Directory.Delete(backup, true);
    }

    private static string ReadGitOutput(string projectRoot, string arguments)
    {
        try
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "git",
                Arguments = "-C \"" + projectRoot.Replace("\"", "\\\"") + "\" " + arguments,
                WorkingDirectory = projectRoot,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (System.Diagnostics.Process process = System.Diagnostics.Process.Start(startInfo))
            {
                if (process != null)
                {
                    string output = process.StandardOutput.ReadToEnd().TrimEnd('\r', '\n');
                    process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    return process.ExitCode == 0 ? output : null;
                }
            }
        }
        catch (System.Exception)
        {
        }
        return null;
    }

    private static void WriteBuildInfo(string outputDirectory, string sourceCommit, string sourceStatus)
    {
        bool sourceStatusKnown = sourceStatus != null;
        int changedPathCount = sourceStatusKnown && !string.IsNullOrWhiteSpace(sourceStatus)
            ? sourceStatus.Split(new[] { '\r', '\n' }, System.StringSplitOptions.RemoveEmptyEntries).Length
            : 0;
        string sourceTree = !sourceStatusKnown ? "unavailable" : changedPathCount == 0 ? "clean" : "modified";
        string editorVersion = Application.unityVersion;
        string buildUtc = System.DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
        string[] lines =
        {
            "Scadryk — UnityPort Windows build",
            "Commit: " + (string.IsNullOrWhiteSpace(sourceCommit) ? "unknown" : sourceCommit.Trim()),
            "Source tree: " + sourceTree,
            "Changed paths before build: " + (sourceStatusKnown ? changedPathCount.ToString(System.Globalization.CultureInfo.InvariantCulture) : "unknown"),
            "Unity Editor: " + editorVersion,
            "Build UTC: " + buildUtc
        };
        File.WriteAllLines(Path.Combine(outputDirectory, "SCADRYK_BUILD_INFO.txt"), lines, new System.Text.UTF8Encoding(false));
    }

}
#endif
