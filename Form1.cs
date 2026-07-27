using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace translator_with_cli;

public sealed class Form1 : Form
{
    private readonly TextBox inputBox = new();
    private readonly TextBox outputBox = new();
    private readonly Button copyButton = new();
    private readonly RadioButton enJpRadio = new();
    private readonly RadioButton anyEnRadio = new();
    private readonly RadioButton codexRadio = new();
    private readonly RadioButton claudeRadio = new();
    private readonly System.Windows.Forms.Timer debounceTimer = new();

    private CancellationTokenSource? translationCancellation;
    private int requestVersion;

    public Form1()
    {
        Text = "Translator";
        MinimumSize = new Size(560, 420);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10F);

        BuildUi();

        debounceTimer.Interval = 1000;
        debounceTimer.Tick += (_, _) =>
        {
            debounceTimer.Stop();
            _ = TranslateAsync();
        };
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        translationCancellation?.Cancel();
        translationCancellation?.Dispose();
        debounceTimer.Dispose();
        base.OnFormClosed(e);
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            ColumnCount = 1,
            RowCount = 4,
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        Controls.Add(root);

        var options = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 8),
        };

        enJpRadio.Text = "en-jp";
        enJpRadio.Checked = true;
        anyEnRadio.Text = "any-en";
        codexRadio.Text = "codex";
        codexRadio.Checked = true;
        claudeRadio.Text = "claude";

        options.Controls.Add(CreateRadioGroup("Direction", enJpRadio, anyEnRadio));
        options.Controls.Add(CreateRadioGroup("CLI", codexRadio, claudeRadio));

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

        static GroupBox CreateRadioGroup(string text, params RadioButton[] radios)
        {
            var group = new GroupBox
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0, 0, 12, 0),
                Padding = new Padding(8, 6, 8, 6),
            };

            var panel = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };

            foreach (var radio in radios)
            {
                radio.AutoSize = true;
                radio.Margin = new Padding(0, 0, 12, 0);
                radio.CheckedChanged += (_, _) =>
                {
                    if (radio.Checked)
                    {
                        _ = ((Form1)radio.FindForm()!).TranslateAsync();
                    }
                };
                panel.Controls.Add(radio);
            }

            group.Controls.Add(panel);
            return group;
        }

        copyButton.Text = "Copy";
        copyButton.AutoSize = true;
        copyButton.Enabled = false;
        copyButton.Click += (_, _) =>
        {
            if (!string.IsNullOrEmpty(outputBox.Text))
            {
                Clipboard.SetText(outputBox.Text);
            }
        };

        var outputHeader = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Margin = new Padding(0, 8, 0, 4),
        };
        outputHeader.Controls.Add(copyButton);

        outputBox.Dock = DockStyle.Fill;
        outputBox.Multiline = true;
        outputBox.ScrollBars = ScrollBars.Vertical;
        outputBox.ReadOnly = true;

        root.Controls.Add(options, 0, 0);
        root.Controls.Add(inputBox, 0, 1);
        root.Controls.Add(outputHeader, 0, 2);
        root.Controls.Add(outputBox, 0, 3);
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
        copyButton.Enabled = false;

        try
        {
            var result = await CliTranslator.TranslateAsync(engine, direction, source, token);
            if (version != requestVersion || token.IsCancellationRequested)
            {
                return;
            }

            outputBox.Text = result.Trim();
            copyButton.Enabled = outputBox.TextLength > 0;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (version == requestVersion)
            {
                outputBox.Text = ex.Message;
                copyButton.Enabled = outputBox.TextLength > 0;
            }
        }
    }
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
        process.StartInfo.StandardOutputEncoding = Encoding.UTF8;
        process.StartInfo.StandardErrorEncoding = Encoding.UTF8;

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
