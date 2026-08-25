using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Data.Sqlite;

namespace translator_with_cli;

public sealed class Form1 : Form
{
    private readonly Panel translationScrollHost = new();
    private readonly TableLayoutPanel translationStack = new();
    private readonly List<TranslationInstance> translationInstances = [];
    private readonly Icon appIcon;
    private bool isClosing;
    private static readonly string[] SpinnerFrames = ["|", "/", "-", "\\"];
    private const int InstanceRowHeight = 220;
    private const int InstanceRowSpacing = 8;
    private const string AppIconFileName = "app.ico";
    private const string FallbackIconFileName = "icon.jpg";

    public Form1()
    {
        Text = "Translator";
        Size = new Size(760, 250);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10F);
        appIcon = LoadAppIcon();
        Icon = appIcon;

        BuildUi();
        LoadPersistedState();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        isClosing = true;
        SavePersistedState();

        foreach (var instance in translationInstances)
        {
            instance.Dispose();
        }

        appIcon.Dispose();
        base.OnFormClosed(e);
    }

    private void BuildUi()
    {
        translationScrollHost.Dock = DockStyle.Fill;
        translationScrollHost.AutoScroll = true;
        translationScrollHost.Padding = new Padding(8);
        translationScrollHost.Resize += (_, _) => ResizeInstanceRows();

        translationStack.Dock = DockStyle.Top;
        translationStack.AutoSize = true;
        translationStack.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        translationStack.ColumnCount = 1;
        translationStack.RowCount = 0;
        translationStack.Padding = new Padding(8);
        translationStack.Margin = new Padding(0);
        translationStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        translationScrollHost.Controls.Add(translationStack);
        Controls.Add(translationScrollHost);

        AddTranslationInstance();
        SetCompactMinimumSize();
    }

    private void AddTranslationInstance(string source = "")
    {
        var instance = CreateTranslationInstance();
        instance.InputBox.Text = source;
        translationInstances.Add(instance);
        translationStack.RowStyles.Add(new RowStyle(SizeType.Absolute, InstanceRowHeight + InstanceRowSpacing));
        translationStack.RowCount = translationStack.RowStyles.Count;
        translationStack.Controls.Add(instance.Container, 0, translationStack.RowCount - 1);
        ResizeInstanceRows();
        RefreshRemoveButtons();
    }

    private void ReplaceTranslationInstances(IEnumerable<PersistedTranslationInstance> persistedInstances)
    {
        foreach (var instance in translationInstances.ToArray())
        {
            translationStack.Controls.Remove(instance.Container);
            instance.Dispose();
        }

        translationInstances.Clear();
        translationStack.RowStyles.Clear();
        translationStack.RowCount = 0;

        foreach (var persistedInstance in persistedInstances)
        {
            var instance = CreateTranslationInstance();
            instance.InputBox.Text = persistedInstance.SourceText;
            instance.OutputBox.Text = persistedInstance.OutputText;
            instance.EnJpRadio.Checked = persistedInstance.Direction == TranslationDirection.EnglishToJapanese;
            instance.AnyEnRadio.Checked = persistedInstance.Direction == TranslationDirection.AnyToEnglish;
            instance.CodexRadio.Checked = persistedInstance.Engine == CliEngine.Codex;
            instance.ClaudeRadio.Checked = persistedInstance.Engine == CliEngine.Claude;
            translationInstances.Add(instance);
            translationStack.RowStyles.Add(new RowStyle(SizeType.Absolute, InstanceRowHeight + InstanceRowSpacing));
            translationStack.RowCount = translationStack.RowStyles.Count;
            translationStack.Controls.Add(instance.Container, 0, translationStack.RowCount - 1);
        }

        if (translationInstances.Count == 0)
        {
            AddTranslationInstance();
            return;
        }

        ResizeInstanceRows();
        RefreshRemoveButtons();
    }

    private TranslationInstance CreateTranslationInstance()
    {
        var container = new TableLayoutPanel
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
            ColumnCount = 3,
            RowCount = 1,
            Height = InstanceRowHeight,
            Margin = new Padding(0, 0, 0, InstanceRowSpacing),
            Padding = new Padding(0),
        };
        container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        container.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var inputBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true,
            AcceptsTab = true,
        };

        var outputBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            ReadOnly = true,
        };

        var loadingLabel = new Label
        {
            Visible = false,
            AutoSize = false,
            Size = new Size(96, 24),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(255, 252, 225),
            ForeColor = Color.FromArgb(64, 64, 64),
            BorderStyle = BorderStyle.FixedSingle,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };

        var inputPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 6, 0),
        };
        inputPanel.Controls.Add(inputBox);
        inputPanel.Controls.Add(loadingLabel);
        loadingLabel.BringToFront();
        inputPanel.Resize += (_, _) => PositionLoading(inputPanel, loadingLabel);

        var outputPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(6, 0, 0, 0),
        };
        outputPanel.Controls.Add(outputBox);

        var enJpRadio = new RadioButton { Text = "en-jp", AutoSize = true, Margin = new Padding(0, 0, 0, 1) };
        var anyEnRadio = new RadioButton { Text = "any-en", AutoSize = true, Checked = true, Margin = new Padding(0, 0, 0, 1) };
        var codexRadio = new RadioButton { Text = "codex", AutoSize = true, Checked = true, Margin = new Padding(0, 0, 0, 1) };
        var claudeRadio = new RadioButton { Text = "claude", AutoSize = true, Margin = new Padding(0, 0, 0, 1) };

        var translateButton = new Button
        {
            Text = "=>",
            Width = 104,
            Height = 30,
            Margin = new Padding(0, 3, 0, 3),
        };

        var addButton = new Button
        {
            Text = "+",
            Width = 48,
            Height = 28,
            Margin = new Padding(0, 0, 3, 0),
        };

        var removeButton = new Button
        {
            Text = "-",
            Width = 48,
            Height = 28,
            Margin = new Padding(0),
        };

        var instance = new TranslationInstance(
            container,
            inputBox,
            outputBox,
            loadingLabel,
            enJpRadio,
            anyEnRadio,
            codexRadio,
            claudeRadio,
            translateButton,
            addButton,
            removeButton);

        translateButton.Click += (_, _) => _ = TranslateAsync(instance);
        addButton.Click += (_, _) => AddTranslationInstance();
        removeButton.Click += (_, _) => RemoveTranslationInstance(instance);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = false,
            Margin = new Padding(0),
            Padding = new Padding(10, 0, 10, 0),
        };

        var directionPanel = CreateRadioPanel(enJpRadio, anyEnRadio);
        var enginePanel = CreateRadioPanel(codexRadio, claudeRadio);
        var instanceButtons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        instanceButtons.Controls.Add(addButton);
        instanceButtons.Controls.Add(removeButton);

        toolbar.Controls.Add(directionPanel);
        toolbar.Controls.Add(enginePanel);
        toolbar.Controls.Add(translateButton);
        toolbar.Controls.Add(instanceButtons);

        container.Controls.Add(inputPanel, 0, 0);
        container.Controls.Add(toolbar, 1, 0);
        container.Controls.Add(outputPanel, 2, 0);

        PositionLoading(inputPanel, loadingLabel);

        return instance;
    }

    private static FlowLayoutPanel CreateRadioPanel(params RadioButton[] radios)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 1),
            Padding = new Padding(0),
        };

        foreach (var radio in radios)
        {
            panel.Controls.Add(radio);
        }

        return panel;
    }

    private void RemoveTranslationInstance(TranslationInstance instance)
    {
        if (translationInstances.Count <= 1)
        {
            RefreshRemoveButtons();
            return;
        }

        var row = translationStack.GetRow(instance.Container);
        translationInstances.Remove(instance);
        translationStack.Controls.Remove(instance.Container);
        if (row >= 0 && row < translationStack.RowStyles.Count)
        {
            translationStack.RowStyles.RemoveAt(row);
        }

        translationStack.RowCount = translationStack.RowStyles.Count;
        instance.Dispose();
        ReindexInstanceRows();
        ResizeInstanceRows();
        RefreshRemoveButtons();
    }

    private void ResizeInstanceRows()
    {
        var width = translationScrollHost.ClientSize.Width
            - translationScrollHost.Padding.Horizontal
            - translationStack.Padding.Horizontal;
        if (translationScrollHost.VerticalScroll.Visible)
        {
            width -= SystemInformation.VerticalScrollBarWidth;
        }

        foreach (var instance in translationInstances)
        {
            instance.Container.Width = Math.Max(480, width);
        }
    }

    private void ReindexInstanceRows()
    {
        for (var index = 0; index < translationInstances.Count; index++)
        {
            translationStack.SetRow(translationInstances[index].Container, index);
        }
    }

    private void RefreshRemoveButtons()
    {
        if (translationInstances.Count == 0 && !isClosing)
        {
            AddTranslationInstance();
            return;
        }

        var canRemove = translationInstances.Count > 1;
        foreach (var instance in translationInstances)
        {
            instance.RemoveButton.Enabled = canRemove;
        }
    }

    private void LoadPersistedState()
    {
        var store = AppStateStore.Load();
        if (store is null)
        {
            return;
        }

        if (store.WindowSize is { Width: > 0, Height: > 0 })
        {
            Size = store.WindowSize.Value;
        }

        ReplaceTranslationInstances(store.Instances);
    }

    private void SavePersistedState()
    {
        var state = new PersistedAppState(
            Size,
            translationInstances.Select(instance => new PersistedTranslationInstance(
                instance.InputBox.Text,
                instance.OutputBox.Text,
                instance.EnJpRadio.Checked ? TranslationDirection.EnglishToJapanese : TranslationDirection.AnyToEnglish,
                instance.CodexRadio.Checked ? CliEngine.Codex : CliEngine.Claude)).ToList());

        AppStateStore.Save(state);
    }

    private async Task TranslateAsync(TranslationInstance instance)
    {
        var version = Interlocked.Increment(ref instance.RequestVersion);
        instance.TranslationCancellation?.Cancel();
        instance.TranslationCancellation?.Dispose();
        instance.TranslationCancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));

        var source = instance.InputBox.Text;
        var direction = instance.EnJpRadio.Checked ? TranslationDirection.EnglishToJapanese : TranslationDirection.AnyToEnglish;
        var engine = instance.CodexRadio.Checked ? CliEngine.Codex : CliEngine.Claude;
        var token = instance.TranslationCancellation.Token;

        instance.OutputBox.Text = string.Empty;
        SetLoading(instance, engine, true);

        try
        {
            var result = await CliTranslator.TranslateAsync(engine, direction, source, token);
            if (version != instance.RequestVersion || token.IsCancellationRequested)
            {
                return;
            }

            instance.OutputBox.Text = NormalizeForTextBox(result.Trim());
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (version == instance.RequestVersion)
            {
                instance.OutputBox.Text = ex.Message;
            }
        }
        finally
        {
            if (version == instance.RequestVersion)
            {
                SetLoading(instance, engine, false);
            }
        }
    }

    private static void SetLoading(TranslationInstance instance, CliEngine engine, bool isLoading)
    {
        if (!isLoading)
        {
            instance.SpinnerTimer.Stop();
            instance.LoadingLabel.Visible = false;
            instance.TranslateButton.Enabled = true;
            return;
        }

        instance.TranslateButton.Enabled = false;
        instance.LoadingEngine = engine == CliEngine.Codex ? "codex" : "claude";
        instance.SpinnerFrame = 0;
        instance.LoadingLabel.Text = $"{instance.LoadingEngine} {SpinnerFrames[instance.SpinnerFrame]}";
        instance.LoadingLabel.Visible = true;
        instance.LoadingLabel.BringToFront();
        instance.SpinnerTimer.Start();
    }

    private static string NormalizeForTextBox(string value)
    {
        return value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal)
            .Replace("\n", Environment.NewLine, StringComparison.Ordinal);
    }

    private static void PositionLoading(Control inputPanel, Control loadingLabel)
    {
        loadingLabel.Location = new Point(
            Math.Max(0, inputPanel.ClientSize.Width - loadingLabel.Width - 20),
            6);
    }

    private void SetCompactMinimumSize()
    {
        var minimumClientHeight = 260;
        var minimumClientWidth = 620;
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

    private sealed class TranslationInstance : IDisposable
    {
        public TranslationInstance(
            TableLayoutPanel container,
            TextBox inputBox,
            TextBox outputBox,
            Label loadingLabel,
            RadioButton enJpRadio,
            RadioButton anyEnRadio,
            RadioButton codexRadio,
            RadioButton claudeRadio,
            Button translateButton,
            Button addButton,
            Button removeButton)
        {
            Container = container;
            InputBox = inputBox;
            OutputBox = outputBox;
            LoadingLabel = loadingLabel;
            EnJpRadio = enJpRadio;
            AnyEnRadio = anyEnRadio;
            CodexRadio = codexRadio;
            ClaudeRadio = claudeRadio;
            TranslateButton = translateButton;
            AddButton = addButton;
            RemoveButton = removeButton;

            SpinnerTimer.Interval = 120;
            SpinnerTimer.Tick += (_, _) =>
            {
                SpinnerFrame = (SpinnerFrame + 1) % SpinnerFrames.Length;
                LoadingLabel.Text = $"{LoadingEngine} {SpinnerFrames[SpinnerFrame]}";
            };
        }

        public TableLayoutPanel Container { get; }
        public TextBox InputBox { get; }
        public TextBox OutputBox { get; }
        public Label LoadingLabel { get; }
        public RadioButton EnJpRadio { get; }
        public RadioButton AnyEnRadio { get; }
        public RadioButton CodexRadio { get; }
        public RadioButton ClaudeRadio { get; }
        public Button TranslateButton { get; }
        public Button AddButton { get; }
        public Button RemoveButton { get; }
        public System.Windows.Forms.Timer SpinnerTimer { get; } = new();
        public CancellationTokenSource? TranslationCancellation { get; set; }
        public string LoadingEngine { get; set; } = string.Empty;
        public int SpinnerFrame { get; set; }
        public int RequestVersion;

        public void Dispose()
        {
            Interlocked.Increment(ref RequestVersion);
            TranslationCancellation?.Cancel();
            TranslationCancellation?.Dispose();
            SpinnerTimer.Dispose();
            Container.Dispose();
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

internal sealed record PersistedAppState(
    Size? WindowSize,
    IReadOnlyList<PersistedTranslationInstance> Instances);

internal sealed record PersistedTranslationInstance(
    string SourceText,
    string OutputText,
    TranslationDirection Direction,
    CliEngine Engine);

internal static class AppStateStore
{
    private const string DatabaseFileName = "translator-state.db";

    public static PersistedAppState? Load()
    {
        try
        {
            using var connection = OpenConnection();
            EnsureSchema(connection);

            var windowSize = LoadWindowSize(connection);
            var instances = new List<PersistedTranslationInstance>();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT source_text, output_text, direction, engine
                FROM translation_instances
                ORDER BY position;
                """;

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                instances.Add(new PersistedTranslationInstance(
                    reader.GetString(0),
                    reader.GetString(1),
                    ParseTranslationDirection(reader.GetString(2)),
                    ParseCliEngine(reader.GetString(3))));
            }

            return new PersistedAppState(windowSize, instances);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(PersistedAppState state)
    {
        try
        {
            using var connection = OpenConnection();
            EnsureSchema(connection);
            using var transaction = connection.BeginTransaction();

            ExecuteNonQuery(connection, transaction, "DELETE FROM app_state;");
            ExecuteNonQuery(connection, transaction, "DELETE FROM translation_instances;");

            if (state.WindowSize is { } windowSize)
            {
                SaveAppStateValue(connection, transaction, "window_width", windowSize.Width.ToString());
                SaveAppStateValue(connection, transaction, "window_height", windowSize.Height.ToString());
            }

            for (var index = 0; index < state.Instances.Count; index++)
            {
                var instance = state.Instances[index];
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    INSERT INTO translation_instances
                        (position, source_text, output_text, direction, engine)
                    VALUES
                        ($position, $source_text, $output_text, $direction, $engine);
                    """;
                command.Parameters.AddWithValue("$position", index);
                command.Parameters.AddWithValue("$source_text", instance.SourceText);
                command.Parameters.AddWithValue("$output_text", instance.OutputText);
                command.Parameters.AddWithValue("$direction", instance.Direction.ToString());
                command.Parameters.AddWithValue("$engine", instance.Engine.ToString());
                command.ExecuteNonQuery();
            }

            transaction.Commit();
        }
        catch
        {
        }
    }

    private static SqliteConnection OpenConnection()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "translator-with-cli");
        Directory.CreateDirectory(directory);

        var connection = new SqliteConnection($"Data Source={Path.Combine(directory, DatabaseFileName)}");
        connection.Open();
        return connection;
    }

    private static void EnsureSchema(SqliteConnection connection)
    {
        ExecuteNonQuery(connection, null, """
            CREATE TABLE IF NOT EXISTS app_state (
                key TEXT PRIMARY KEY NOT NULL,
                value TEXT NOT NULL
            );
            """);

        ExecuteNonQuery(connection, null, """
            CREATE TABLE IF NOT EXISTS translation_instances (
                position INTEGER PRIMARY KEY NOT NULL,
                source_text TEXT NOT NULL,
                output_text TEXT NOT NULL,
                direction TEXT NOT NULL,
                engine TEXT NOT NULL
            );
            """);
    }

    private static Size? LoadWindowSize(SqliteConnection connection)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key, value FROM app_state;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            values[reader.GetString(0)] = reader.GetString(1);
        }

        if (values.TryGetValue("window_width", out var widthValue)
            && values.TryGetValue("window_height", out var heightValue)
            && int.TryParse(widthValue, out var width)
            && int.TryParse(heightValue, out var height))
        {
            return new Size(width, height);
        }

        return null;
    }

    private static void SaveAppStateValue(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string key,
        string value)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO app_state (key, value)
            VALUES ($key, $value);
            """;
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    private static void ExecuteNonQuery(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string commandText)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = commandText;
        command.ExecuteNonQuery();
    }

    private static TranslationDirection ParseTranslationDirection(string value)
    {
        return Enum.TryParse<TranslationDirection>(value, out var direction)
            ? direction
            : TranslationDirection.AnyToEnglish;
    }

    private static CliEngine ParseCliEngine(string value)
    {
        return Enum.TryParse<CliEngine>(value, out var engine)
            ? engine
            : CliEngine.Codex;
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
