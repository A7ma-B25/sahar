namespace Sahar.Core.Tasks;

/// <summary>2أ (spec §6.6): what a task is for. Stored as a number: a new one goes last.</summary>
public enum TaskRole { Chat, Life, Study, Dig, Research }

/// <summary>Stored as a number: a new one goes last.</summary>
public enum TaskState { Waiting, Running, Done, Failed, Stopped }

/// <summary>Who does the work. Stored as a number: a new one goes last.</summary>
public enum TaskBrain { Local, Online, Hermes, None }

/// <summary>2أ (spec §6.6): one record for every piece of her background work. <see cref="Source"/> is a code (chat, voice,
/// draft…), never his words; <see cref="Error"/> is a code or a type name, never a message.</summary>
public sealed record SaharTask(string Id, string? ParentId, TaskRole Role, TaskState State, TaskBrain Brain,
    DateTimeOffset Created, DateTimeOffset? Due, string? Source = null, string? Error = null);
