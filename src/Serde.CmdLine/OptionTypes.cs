
using System.Collections.Immutable;

namespace Serde.CmdLine;

internal enum FieldKind
{
    /// <summary>
    /// No field matched
    /// </summary>
    None,
    /// <summary>
    /// An option field matched (requires incrementing arg index)
    /// </summary>
    Option,
    /// <summary>
    /// A list option matched. Its value is collected, and the list is read once the args run out.
    /// </summary>
    ListOption,
    /// <summary>
    /// A subcommand field matched (requires incrementing arg index)
    /// </summary>
    SubCommand,
    /// <summary>
    /// A command group field matched (does not increment arg index)
    /// </summary>
    CommandGroup,
    /// <summary>
    /// A parameter field matched (requires incrementing param index)
    /// </summary>
    Parameter
}

// IsList: the option is a collection. Each occurrence adds a value, and the values are read
// together once the args run out.
internal record struct Option(
    ImmutableArray<string> FlagNames,
    int FieldIndex,
    bool HasArg,
    bool IsList
);

/// <summary>
/// An option held back for a parent command, with its value if it takes one.
/// </summary>
internal record struct SkippedOption(string Flag, string? Value);

internal record struct SubCommand(string Name, int FieldIndex);

internal record struct CommandGroup(
    int FieldIndex,
    ISerdeInfo SerdeInfo,
    ImmutableArray<string> CommandNames
);

internal record struct Parameter(int Ordinal, int FieldIndex);

internal record struct Command(
    ISerdeInfo Info,
    ImmutableArray<Option> Options,
    ImmutableArray<SubCommand> SubCommands,
    ImmutableArray<CommandGroup> CommandGroups,
    ImmutableArray<Parameter> Parameters
);