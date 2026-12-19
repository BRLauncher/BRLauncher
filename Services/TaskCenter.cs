using System.Globalization;

namespace Gta6Launcher.Services;

public enum LauncherTaskState { Running, Completed, Failed, Canceled }

/// <summary>Retrato imutável de uma tarefa para a tela "Tarefas".</summary>
public sealed record LauncherTaskSnapshot(
    string Id,
    string Title,
    string Category,
    string Detail,
    string LogLine,
    double Progress,
    LauncherTaskState State,
    DateTime StartedAt,
    DateTime? FinishedAt,
    string Error)
{
    public bool IsIndeterminate => Progress < 0 && State == LauncherTaskState.Running;
    public bool IsRunning => State == LauncherTaskState.Running;
    public double ElapsedSeconds => Math.Max(0, ((FinishedAt ?? DateTime.Now) - StartedAt).TotalSeconds);
    public string ElapsedLabel
    {
        get
        {
            var t = TimeSpan.FromSeconds(ElapsedSeconds);
            return t.TotalHours >= 1
                ? $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}"
                : $"{t.Minutes:00}:{t.Seconds:00}";
        }
    }
    public string ProgressLabel => State switch
    {
        LauncherTaskState.Completed => "100%",
        _ when IsIndeterminate => "AO VIVO",
        _ => Math.Clamp(Progress, 0, 100).ToString("0", CultureInfo.InvariantCulture) + "%"
    };
}

/// <summary>
/// Central de tarefas da sessão do BRLauncher. Cada operação relevante (Escanear PC, perfis,
/// shaders, runtimes, mods, jogo, volante) abre uma tarefa e informa o progresso real em tempo
/// real. Thread-safe: processos em segundo plano podem chamar Report/Log diretamente.
/// </summary>
public static class TaskCenter
{
    private const int MaxEntries = 120;
    private static readonly object Sync = new();
    private static readonly List<Entry> Entries = new();
    private static readonly Dictionary<string, Entry> ById = new();
    private static long _version;
    private static long _nextId;

    /// <summary>Muda a cada alteração; a UI usa para só redesenhar quando algo realmente mudou.</summary>
    public static long Version => Interlocked.Read(ref _version);

    public static TaskHandle Begin(string title, string category)
    {
        var entry = new Entry
        {
            Id = "task-" + Interlocked.Increment(ref _nextId),
            Title = title,
            Category = category,
            StartedAt = DateTime.Now,
            Progress = -1,
            State = LauncherTaskState.Running
        };
        lock (Sync)
        {
            Entries.Add(entry);
            ById[entry.Id] = entry;
            TrimLocked();
            _version++;
        }
        return new TaskHandle(entry);
    }

    public static IReadOnlyList<LauncherTaskSnapshot> Snapshot()
    {
        lock (Sync)
        {
            return Entries
                .OrderByDescending(e => e.State == LauncherTaskState.Running)
                .ThenByDescending(e => e.StartedAt)
                .Select(e => new LauncherTaskSnapshot(
                    e.Id, e.Title, e.Category, e.Detail, e.LogLine, e.Progress, e.State, e.StartedAt, e.FinishedAt, e.Error))
                .ToList();
        }
    }

    /// <summary>Remove o histórico já finalizado; tarefas em andamento continuam.</summary>
    public static int ClearFinished()
    {
        int removed;
        lock (Sync)
        {
            removed = Entries.Count(e => e.State != LauncherTaskState.Running);
            if (removed == 0) return 0;
            Entries.RemoveAll(e => e.State != LauncherTaskState.Running);
            ById.Clear();
            foreach (var e in Entries) ById[e.Id] = e;
            _version++;
        }
        return removed;
    }

    internal static void Update(Entry entry, double? progress, string? detail, string? logLine)
    {
        lock (Sync)
        {
            if (entry.State != LauncherTaskState.Running) return;
            if (progress is double p) entry.Progress = p < 0 ? -1 : Math.Clamp(p, 0, 100);
            if (detail != null) entry.Detail = detail;
            if (logLine != null) entry.LogLine = Short(logLine, 320);
            _version++;
        }
    }

    internal static void Finish(Entry entry, LauncherTaskState state, string? detail)
    {
        lock (Sync)
        {
            if (entry.State != LauncherTaskState.Running) return;
            entry.State = state;
            entry.FinishedAt = DateTime.Now;
            if (detail != null) entry.Detail = detail;
            if (state == LauncherTaskState.Completed) entry.Progress = 100;
            if (state == LauncherTaskState.Failed) entry.Error = detail ?? entry.Detail;
            _version++;
        }
    }

    private static void TrimLocked()
    {
        while (Entries.Count > MaxEntries)
        {
            var oldest = Entries.FirstOrDefault(e => e.State != LauncherTaskState.Running);
            if (oldest == null) break;
            Entries.Remove(oldest);
            ById.Remove(oldest.Id);
        }
    }

    private static string Short(string text, int max)
    {
        var clean = string.Join(' ', text.Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
        return clean.Length <= max ? clean : clean[..(max - 1)] + "…";
    }

    internal sealed class Entry
    {
        public required string Id;
        public required string Title;
        public required string Category;
        public string Detail = "";
        public string LogLine = "";
        public double Progress = -1;
        public LauncherTaskState State = LauncherTaskState.Running;
        public DateTime StartedAt;
        public DateTime? FinishedAt;
        public string Error = "";
    }
}

/// <summary>Referência de acompanhamento de uma tarefa aberta por <see cref="TaskCenter.Begin"/>.</summary>
public sealed class TaskHandle
{
    private readonly TaskCenter.Entry _entry;
    private double _progress = -1;
    internal TaskHandle(TaskCenter.Entry entry) => _entry = entry;
    public string Id => _entry.Id;
    public bool IsRunning => _entry.State == LauncherTaskState.Running;

    /// <summary>Informa progresso (0..100) ou -1 para modo indeterminado; atualiza a etapa em tempo real.</summary>
    public TaskHandle Report(double progress, string? detail = null, string? logLine = null)
    {
        _progress = progress;
        TaskCenter.Update(_entry, progress, detail, logLine);
        return this;
    }

    /// <summary>Troca só a etapa corrente, mantendo o progresso numérico anterior (ou indeterminado).</summary>
    public TaskHandle Step(string detail) => Report(_progress, detail);

    /// <summary>Atualiza apenas a última linha de log, sem mudar o percentual.</summary>
    public TaskHandle Log(string line)
    {
        TaskCenter.Update(_entry, null, null, line);
        return this;
    }

    public void Complete(string? detail = null) => TaskCenter.Finish(_entry, LauncherTaskState.Completed, detail);
    public void Fail(string error) => TaskCenter.Finish(_entry, LauncherTaskState.Failed, error);
    public void Cancel(string? detail = "Cancelada pelo usuário.") => TaskCenter.Finish(_entry, LauncherTaskState.Canceled, detail);
}
