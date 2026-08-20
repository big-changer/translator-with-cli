using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace translator_with_cli;

public sealed class Form1 : Form
{
    private readonly TextBox inputBox = new();
    private readonly TextBox outputBox = new();
    private readonly Label loadingLabel = new();
    private readonly Icon appIcon;
    private readonly RadioButton enJpRadio = new();
    private readonly RadioButton anyEnRadio = new();
    private readonly RadioButton codexRadio = new();
    private readonly RadioButton claudeRadio = new();
    private readonly System.Windows.Forms.Timer debounceTimer = new();
    private readonly System.Windows.Forms.Timer spinnerTimer = new();

    private CancellationTokenSource? translationCancellation;
    private string loadingEngine = string.Empty;
    private int spinnerFrame;
    private int requestVersion;
    private static readonly string[] SpinnerFrames = ["|", "/", "-", "\\"];
    private const string AppIconFileName = "app.ico";
    private const string FallbackIconFileName = "icon.jpg";

    public Form1()
    {
        Text = "Translator";
        Size = new Size(760, 150);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10F);
        appIcon = LoadAppIcon();
        Icon = appIcon;

        BuildUi();

        debounceTimer.Interval = 1000;
        debounceTimer.Tick += (_, _) =>
        {
            debounceTimer.Stop();
            _ = TranslateAsync();
        };

        spinnerTimer.Interval = 120;
        spinnerTimer.Tick += (_, _) =>
        {
            spinnerFrame = (spinnerFrame + 1) % SpinnerFrames.Length;
            loadingLabel.Text = $"{loadingEngine} {SpinnerFrames[spinnerFrame]}";
        };
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        translationCancellation?.Cancel();
        translationCancellation?.Dispose();
        debounceTimer.Dispose();
        spinnerTimer.Dispose();
        appIcon.Dispose();
        base.OnFormClosed(e);
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            ColumnCount = 3,
            RowCount = 1,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        Controls.Add(root);

        var options = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0, 0, 10, 0),
            Padding = new Padding(0),
        };
        options.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        options.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        enJpRadio.Text = "en-jp";
        anyEnRadio.Text = "any-en";
        anyEnRadio.Checked = true;
        codexRadio.Text = "codex";
        codexRadio.Checked = true;
        claudeRadio.Text = "claude";

        options.Controls.Add(CreateRadioPanel(enJpRadio, anyEnRadio), 0, 0);
        options.Controls.Add(CreateRadioPanel(codexRadio, claudeRadio), 0, 1);

        inputBox.Dock = DockStyle.Fill;
        inputBox.Multiline = true;
        inputBox.ScrollBars = ScrollBars.Vertical;
        inputBox.AcceptsReturn = true;
        inputBox.AcceptsTab = true;
        inputBox.TextChanged += (_, _) =>
        {
            debounceTimer.Stop();
            debounceTimer.Start();
        };

        var inputPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 5, 0),
        };
        inputPanel.Controls.Add(inputBox);

        loadingLabel.Visible = false;
        loadingLabel.AutoSize = false;
        loadingLabel.Size = new Size(96, 24);
        loadingLabel.TextAlign = ContentAlignment.MiddleCenter;
        loadingLabel.BackColor = Color.FromArgb(255, 252, 225);
        loadingLabel.ForeColor = Color.FromArgb(64, 64, 64);
        loadingLabel.BorderStyle = BorderStyle.FixedSingle;
        loadingLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        inputPanel.Controls.Add(loadingLabel);
        loadingLabel.BringToFront();
        inputPanel.Resize += (_, _) => PositionInputLoading(inputPanel);

        static FlowLayoutPanel CreateRadioPanel(params RadioButton[] radios)
        {
            var panel = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };

            foreach (var radio in radios)
            {
                radio.AutoSize = true;
                radio.Margin = new Padding(0, 0, 0, 4);
                radio.CheckedChanged += (_, _) =>
                {
                    if (radio.Checked)
                    {
                        _ = ((Form1)radio.FindForm()!).TranslateAsync();
                    }
                };
                panel.Controls.Add(radio);
            }

            return panel;
        }

        outputBox.Dock = DockStyle.Fill;
        outputBox.Multiline = true;
        outputBox.ScrollBars = ScrollBars.Vertical;
        outputBox.ReadOnly = true;

        var outputPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(5, 0, 0, 0),
        };
        outputPanel.Controls.Add(outputBox);

        root.Controls.Add(options, 0, 0);
        root.Controls.Add(inputPanel, 1, 0);
        root.Controls.Add(outputPanel, 2, 0);

        PositionInputLoading(inputPanel);
        SetCompactMinimumSize(options);
    }

    private async Task TranslateAsync()
    {
        var version = Interlocked.Increment(ref requestVersion);
        translationCancellation?.Cancel();
        translationCancellation?.Dispose();
        translationCancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));

        var source = inputBox.Text;
        var direction = enJpRadio.Checked ? TranslationDirection.EnglishToJapanese : TranslationDirection.AnyToEnglish;
        var engine = codexRadio.Checked ? CliEngine.Codex : CliEngine.Claude;
        var token = translationCancellation.Token;

        outputBox.Text = string.Empty;
        SetLoading(engine, true);

        try
        {
            var result = await CliTranslator.TranslateAsync(engine, direction, source, token);
            if (version != requestVersion || token.IsCancellationRequested)
            {
                return;
            }

            outputBox.Text = NormalizeForTextBox(result.Trim());
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (version == requestVersion)
            {
                outputBox.Text = ex.Message;
            }
        }
        finally
        {
            if (version == requestVersion)
            {
                SetLoading(engine, false);
            }
        }
    }

    private void SetLoading(CliEngine engine, bool isLoading)
    {
        if (!isLoading)
        {
            spinnerTimer.Stop();
            loadingLabel.Visible = false;
            return;
        }

        loadingEngine = engine == CliEngine.Codex ? "codex" : "claude";
        spinnerFrame = 0;
        loadingLabel.Text = $"{loadingEngine} {SpinnerFrames[spinnerFrame]}";
        loadingLabel.Visible = true;
        loadingLabel.BringToFront();
        spinnerTimer.Start();
    }

    private static string NormalizeForTextBox(string value)
    {
        return value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal)
            .Replace("\n", Environment.NewLine, StringComparison.Ordinal);
    }

    private void PositionInputLoading(Control inputPanel)
    {
        loadingLabel.Location = new Point(
            Math.Max(0, inputPanel.ClientSize.Width - loadingLabel.Width - 20),
            6);
    }

    private void SetCompactMinimumSize(Control options)
    {
        var minimumClientHeight = options.PreferredSize.Height + Padding.Vertical + 16;
        var minimumClientWidth = 520;
        var borderWidth = Width - ClientSize.Width;
        var borderHeight = Height - ClientSize.Height;

        MinimumSize = new Size(
            minimumClientWidth + borderWidth,
            minimumClientHeight + borderHeight);

        if (Height < MinimumSize.Height)
        {
            Height = MinimumSize.Height;
        }
    }

    private static Icon LoadAppIcon()
    {
        var iconPath = FindAppIconPath();
        if (iconPath is null)
        {
            return (Icon)SystemIcons.Application.Clone();
        }

        if (Path.GetExtension(iconPath).Equals(".ico", StringComparison.OrdinalIgnoreCase))
        {
            return new Icon(iconPath);
        }

        using var source = Image.FromFile(iconPath);
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            graphics.DrawImage(source, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static string? FindAppIconPath()
    {
        foreach (var directory in new[] { AppContext.BaseDirectory, Application.StartupPath, Environment.CurrentDirectory })
        {
            foreach (var fileName in new[] { AppIconFileName, FallbackIconFileName })
            {
                var candidate = Path.Combine(directory, fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}

internal enum TranslationDirection
{
    EnglishToJapanese,
    AnyToEnglish,
}

internal enum CliEngine
{
    Codex,
    Claude,
}

internal static class CliTranslator
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static Task<string> TranslateAsync(
        CliEngine engine,
        TranslationDirection direction,
        string source,
        CancellationToken cancellationToken)
    {
        var prompt = BuildPrompt(direction, source);
        return engine switch
        {
            CliEngine.Codex => RunCodexAsync(prompt, cancellationToken),
            CliEngine.Claude => RunClaudeAsync(prompt, cancellationToken),
            _ => throw new InvalidOperationException("Unknown CLI engine."),
        };
    }

    private static string BuildPrompt(TranslationDirection direction, string source)
    {
        var instruction = direction == TranslationDirection.EnglishToJapanese
            ? "Translate the source text into natural Japanese."
            : "Translate the source text into natural English.";

        return $"""
            {instruction}
            Preserve the source text formatting, including line breaks, blank lines, indentation, bullets, numbering, and paragraph structure.
            Return only the translated text.
            Do not include explanations, labels, markdown, quotes, or alternatives.
            If the source text is empty, return an empty response.

            Source text:
            {source}
            """;
    }

    private static async Task<string> RunCodexAsync(string prompt, CancellationToken cancellationToken)
    {
        var outputFile = Path.Combine(Path.GetTempPath(), $"translator-codex-{Guid.NewGuid():N}.txt");

        try
        {
            var result = await RunProcessAsync(
                "codex",
                [
                    "exec",
                    "--ephemeral",
                    "--sandbox",
                    "read-only",
                    "--color",
                    "never",
                    "--output-last-message",
                    outputFile,
                    "-"
                ],
                prompt,
                cancellationToken);

            if (File.Exists(outputFile))
            {
                var translated = await File.ReadAllTextAsync(outputFile, cancellationToken);
                return translated;
            }

            return result.StandardOutput;
        }
        finally
        {
            try
            {
                if (File.Exists(outputFile))
                {
                    File.Delete(outputFile);
                }
            }
            catch
            {
            }
        }
    }

    private static async Task<string> RunClaudeAsync(string prompt, CancellationToken cancellationToken)
    {
        var result = await RunProcessAsync(
            "claude",
            [
                "-p",
                "--output-format",
                "text",
                "--no-session-persistence",
                "--tools",
                ""
            ],
            prompt,
            cancellationToken);

        return result.StandardOutput;
    }

    private static async Task<ProcessResult> RunProcessAsync(
        string fileName,
        string[] arguments,
        string standardInput,
        CancellationToken cancellationToken)
    {
        var command = ResolveCommand(fileName);

        using var process = new Process();
        process.StartInfo.FileName = command.FileName;
        process.StartInfo.UseShellExecute = false;
        process.StartInfo.RedirectStandardInput = true;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;
        process.StartInfo.CreateNoWindow = true;
        process.StartInfo.StandardInputEncoding = Utf8NoBom;
        process.StartInfo.StandardOutputEncoding = Utf8NoBom;
        process.StartInfo.StandardErrorEncoding = Utf8NoBom;

        if (command.RunThroughCmd)
        {
            process.StartInfo.Arguments = BuildCmdArguments(command.CommandPath, arguments);
        }
        else
        {
            foreach (var argument in arguments)
            {
                process.StartInfo.ArgumentList.Add(argument);
            }
        }

        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException)
        {
            throw new InvalidOperationException($"{fileName} CLI was not found on PATH.");
        }

        await process.StandardInput.WriteAsync(standardInput.AsMemory(), cancellationToken);
        process.StandardInput.Close();

        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
            }

            throw;
        }

        var output = await outputTask;
        var error = await errorTask;

        if (process.ExitCode != 0)
        {
            var message = string.IsNullOrWhiteSpace(error) ? output : error;
            throw new InvalidOperationException(message.Trim());
        }

        return new ProcessResult(output, error);
    }

    private static CommandResolution ResolveCommand(string commandName)
    {
        var candidates = EnumerateCommandCandidates(commandName).Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var candidate in candidates)
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            var extension = Path.GetExtension(candidate);
            if (extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase))
            {
                return new CommandResolution(
                    Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
                    candidate,
                    RunThroughCmd: true);
            }

            return new CommandResolution(candidate, candidate, RunThroughCmd: false);
        }

        throw new InvalidOperationException(
            $"{commandName} CLI was not found. Restart Windows or launch this app from a terminal where `{commandName}` works, then try again.");
    }

    private static IEnumerable<string> EnumerateCommandCandidates(string commandName)
    {
        var extensions = OperatingSystem.IsWindows()
            ? new[] { ".exe", ".cmd", ".bat", "" }
            : new[] { "" };

        if (Path.IsPathFullyQualified(commandName) || commandName.Contains(Path.DirectorySeparatorChar))
        {
            foreach (var extension in extensions)
            {
                yield return Path.HasExtension(commandName) ? commandName : commandName + extension;
            }

            yield break;
        }

        foreach (var directory in EnumerateSearchDirectories())
        {
            foreach (var extension in extensions)
            {
                yield return Path.Combine(directory, commandName + extension);
            }
        }
    }

    private static IEnumerable<string> EnumerateSearchDirectories()
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            yield return directory;
        }

        foreach (var variable in new[] { "NVM_SYMLINK", "APPDATA", "LOCALAPPDATA", "USERPROFILE" })
        {
            var value = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(value))
            {
                yield return variable switch
                {
                    "APPDATA" => Path.Combine(value, "npm"),
                    "LOCALAPPDATA" => Path.Combine(value, "Programs"),
                    _ => value,
                };
            }
        }
    }

    private static string BuildCmdArguments(string commandPath, string[] arguments)
    {
        var command = string.Join(" ", new[] { commandPath }.Concat(arguments).Select(QuoteForCmd));
        return $"/d /s /c \"{command}\"";
    }

    private static string QuoteForCmd(string value)
    {
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private sealed record CommandResolution(string FileName, string CommandPath, bool RunThroughCmd);

    private sealed record ProcessResult(string StandardOutput, string StandardError);
}
