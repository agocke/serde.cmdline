using System;
using System.Collections.Generic;
using System.Linq;
using Spectre.Console;
using StaticCs;

namespace Serde.CmdLine;

/// <summary>
/// Parses command-line arguments into a command type and generates help text for it.
/// </summary>
/// <remarks>
/// A command type is a <c>[GenerateDeserialize]</c> type whose members are marked with
/// <see cref="CommandOptionAttribute"/>, <see cref="CommandParameterAttribute"/>,
/// <see cref="CommandAttribute"/> or <see cref="CommandGroupAttribute"/>.
/// </remarks>
public static class CmdLine
{
    /// <summary>
    /// The result of <see cref="ParseRawWithHelp{T}(string[])"/>: either the parsed command, or
    /// a request for help.
    /// </summary>
    [Closed]
    public abstract record ParsedArgsOrHelpInfos<TArgs>
    {
        private ParsedArgsOrHelpInfos() { }

        /// <summary>
        /// The arguments were parsed and no help was requested.
        /// </summary>
        /// <param name="Args">The parsed command.</param>
        public sealed record Parsed(TArgs Args) : ParsedArgsOrHelpInfos<TArgs>;

        /// <summary>
        /// <c>-h</c> or <c>--help</c> was given.
        /// </summary>
        /// <param name="HelpInfos">
        /// The command each help flag applied to, in the order the flags appeared. Pass one to
        /// <see cref="GetHelpText(ISerdeInfo, ISerdeInfo, bool)"/> to print its help.
        /// </param>
        public sealed record Help(IReadOnlyList<ISerdeInfo> HelpInfos) : ParsedArgsOrHelpInfos<TArgs>;
    }

    /// <summary>
    /// Parse the command-line arguments into a command, handling <c>-h</c> and <c>--help</c>.
    /// Nothing is printed.
    /// </summary>
    /// <remarks>
    /// If help was requested, errors such as a missing required option are ignored and
    /// <see cref="ParsedArgsOrHelpInfos{TArgs}.Help"/> is returned.
    /// </remarks>
    /// <exception cref="ArgumentSyntaxException">The arguments don't match the command.</exception>
    public static ParsedArgsOrHelpInfos<T> ParseRawWithHelp<T>(string[] args)
        where T : IDeserializeProvider<T>
    {
        using var deserializer = new Deserializer(args, handleHelp: true);
        try
        {
            var cmd = T.Instance.Deserialize(deserializer);
            if (deserializer.HelpInfos.Count > 0)
            {
                return new ParsedArgsOrHelpInfos<T>.Help(deserializer.HelpInfos);
            }
            else
            {
                deserializer.CheckAllArgsConsumed();
                return new ParsedArgsOrHelpInfos<T>.Parsed(cmd);
            }
        }
        catch (DeserializeException e)
        {
            // If the deserializer was created and there's at least one help info added, provide a
            // null command and the help infos, ignoring what would otherwise be an error.
            if (deserializer.HelpInfos.Count > 0)
            {
                return new ParsedArgsOrHelpInfos<T>.Help(deserializer.HelpInfos);
            }
            throw new ArgumentSyntaxException(e.Message, e);
        }
    }

    /// <summary>
    /// Parse the command-line arguments into a command. Help flags aren't handled, so <c>-h</c>
    /// and <c>--help</c> are treated like any other argument. Nothing is printed.
    /// </summary>
    /// <exception cref="ArgumentSyntaxException">The arguments don't match the command.</exception>
    public static T ParseRaw<T>(string[] args) where T : IDeserializeProvider<T>
    {
        try
        {
            using var deserializer = new Deserializer(args, handleHelp: false);
            var cmd = T.Instance.Deserialize(deserializer);
            deserializer.CheckAllArgsConsumed();
            return cmd;
        }
        catch (DeserializeException e)
        {
            throw new ArgumentSyntaxException(e.Message, e);
        }
    }

    /// <summary>
    /// The result of <see cref="Parse{T}(string[], IAnsiConsole)"/>.
    /// </summary>
    [Closed]
    public abstract record ParseResult<T>
    {
        private ParseResult() { }

        /// <summary>
        /// The arguments were parsed and no help was requested.
        /// </summary>
        /// <param name="Command">The parsed command.</param>
        public sealed record Parsed(T Command) : ParseResult<T>;

        /// <summary>
        /// <c>-h</c> or <c>--help</c> was given, and the help has been printed.
        /// </summary>
        public sealed record HelpShown : ParseResult<T>;

        /// <summary>
        /// The arguments were invalid. The error and the top-level help have been printed.
        /// </summary>
        /// <param name="Message">The error message.</param>
        public sealed record Error(string Message) : ParseResult<T>;
    }

    /// <summary>
    /// Parse the command-line arguments into a command, printing help or errors to
    /// <paramref name="console"/>.
    /// </summary>
    /// <remarks>
    /// If help was requested, the help for the command it applied to is printed. If the arguments
    /// are invalid, the error is printed, followed by the help for the top-level command.
    /// </remarks>
    public static ParseResult<T> Parse<T>(string[] args, IAnsiConsole console)
        where T : IDeserializeProvider<T>
    {
        try
        {
            switch (ParseRawWithHelp<T>(args))
            {
                case ParsedArgsOrHelpInfos<T>.Parsed(var value):
                    return new ParseResult<T>.Parsed(value);
                case ParsedArgsOrHelpInfos<T>.Help(var helpInfos):
                    var rootInfo = SerdeInfoProvider.GetDeserializeInfo<T>();
                    console.WriteLine(GetHelpText(rootInfo, helpInfos.Last(), includeHelp: true));
                    return new ParseResult<T>.HelpShown();
                default:
                    throw new InvalidOperationException();
            }
        }
        catch (ArgumentSyntaxException ex)
        {
            console.WriteLine("error: " + ex.Message);
            console.WriteLine(GetHelpText<T>());
            return new ParseResult<T>.Error(ex.Message);
        }
    }

    /// <summary>
    /// Parse the command-line arguments into a command, printing help or errors to
    /// <paramref name="console"/>.
    /// </summary>
    /// <remarks>
    /// This returns false both when help was requested and when the arguments are invalid. Use
    /// <see cref="Parse{T}(string[], IAnsiConsole)"/> to tell the two apart.
    /// </remarks>
    /// <returns>True if the arguments were parsed into <paramref name="cmd"/>.</returns>
    public static bool TryParse<T>(string[] args, IAnsiConsole console, out T cmd)
        where T : IDeserializeProvider<T>
    {
        if (Parse<T>(args, console) is ParseResult<T>.Parsed(var value))
        {
            cmd = value;
            return true;
        }
        cmd = default!;
        return false;
    }

    /// <summary>
    /// Generate help text for the command type <typeparamref name="T"/>.
    /// </summary>
    /// <param name="includeHelp">
    /// List <c>-h, --help</c> among the options, unless the command declares one of them itself.
    /// </param>
    public static string GetHelpText<T>(bool includeHelp = false)
        where T : IDeserializeProvider<T>
    {
        var rootInfo = SerdeInfoProvider.GetDeserializeInfo<T>();
        return GetHelpText(rootInfo, includeHelp);
    }

    /// <summary>
    /// Generate help text for the command described by <paramref name="rootInfo"/>.
    /// </summary>
    /// <param name="rootInfo">The top-level command.</param>
    /// <param name="includeHelp">
    /// List <c>-h, --help</c> among the options, unless the command declares one of them itself.
    /// </param>
    public static string GetHelpText(ISerdeInfo rootInfo, bool includeHelp = false) => GetHelpText(rootInfo, rootInfo, includeHelp);

    /// <summary>
    /// Generate help text for a subcommand. The usage line shows the full command path from
    /// <paramref name="rootInfo"/> down to <paramref name="targetInfo"/>.
    /// </summary>
    /// <param name="rootInfo">The top-level command.</param>
    /// <param name="targetInfo">The command to describe: <paramref name="rootInfo"/> or one of its subcommands.</param>
    /// <param name="includeHelp">
    /// List <c>-h, --help</c> among the options, unless the command declares one of them itself.
    /// </param>
    public static string GetHelpText(ISerdeInfo rootInfo, ISerdeInfo targetInfo, bool includeHelp = false)
    {
        var args = new List<(string Name, string? Description)>();
        var options = new List<(string[] Patterns, string? Name, string? Description, bool Required, bool Repeated)>();
        string? commandsName = null;
        var commands = new List<(string Name, string? Summary, string? Description)>();
        for (int fieldIndex = 0; fieldIndex < targetInfo.FieldCount; fieldIndex++)
        {
            var attrs = targetInfo.GetFieldAttributes(fieldIndex);
            foreach (var attr in attrs)
            {
                if (attr is { AttributeType: { Name: nameof(CommandOptionAttribute) },
                              ConstructorArguments: [ { Value: string flagNames } ],
                              NamedArguments: var namedArgs })
                {
                    if (IsHidden(namedArgs))
                    {
                        continue;
                    }
                    // Consider boolean fields (nullable or with an initializer) as flag options.
#pragma warning disable SerdeExperimentalFieldInfo
                    var fieldInfo = targetInfo.GetFieldInfo(fieldIndex);
                    var unwrapped = fieldInfo.Kind == InfoKind.Nullable ? fieldInfo.GetFieldInfo(0) : fieldInfo;
                    var repeated = unwrapped.Kind == InfoKind.List;

                    var optionName = fieldInfo.PrimitiveKind is PrimitiveKind.Bool
                        || (fieldInfo.Kind == InfoKind.Nullable && fieldInfo.GetFieldInfo(0).PrimitiveKind is PrimitiveKind.Bool)
#pragma warning restore SerdeExperimentalFieldInfo
                        ? null
                        : $"<{targetInfo.GetFieldStringName(fieldIndex)}>";
                    string? desc = GetDescription(namedArgs);
                    options.Add((flagNames.Split('|'), optionName, desc, IsRequired(attrs), repeated));
                }
                else if (attr is { AttributeType: { Name: nameof(CommandParameterAttribute) },
                               ConstructorArguments: [ { Value: int paramIndex }, { Value: string paramName } ],
                               NamedArguments: var namedArgs2 })
                {
                    if (IsHidden(namedArgs2))
                    {
                        continue;
                    }
                    string? desc = GetDescription(namedArgs2);
#pragma warning disable SerdeExperimentalFieldInfo
                    var paramInfo = targetInfo.GetFieldInfo(fieldIndex);
                    if (paramInfo.Kind == InfoKind.Nullable)
                    {
                        paramInfo = paramInfo.GetFieldInfo(0);
                    }
#pragma warning restore SerdeExperimentalFieldInfo
                    var variadic = paramInfo.Kind == InfoKind.List ? "..." : "";
                    args.Add(($"<{paramName}>{variadic}", desc));
                }
                else if (attr is { AttributeType: { Name: nameof(CommandGroupAttribute) },
                                   ConstructorArguments: [ { Value: string commandName }],
                                   NamedArguments: var namedGroupArgs
                                 })
                {
                    if (IsHidden(namedGroupArgs))
                    {
                        continue;
                    }
                    commandsName ??= commandName;
#pragma warning disable SerdeExperimentalFieldInfo
                    var info = targetInfo.GetFieldInfo(fieldIndex);
                    // If the info is a nullable wrapper, unwrap it first.
                    if (info.Kind == InfoKind.Nullable)
                    {
                        info = info.GetFieldInfo(0);
                    }
#pragma warning restore SerdeExperimentalFieldInfo

                    foreach (var caseInfo in ((IUnionSerdeInfo)info).CaseInfos)
                    {
                        AddCommand(commands, caseInfo);
                    }
                }
                else if (attr is { AttributeType: { Name: nameof(CommandAttribute) },
                                   NamedArguments: var namedCmdArgs })
                {
                    if (IsHidden(namedCmdArgs))
                    {
                        continue;
                    }
#pragma warning disable SerdeExperimentalFieldInfo
                    var info = targetInfo.GetFieldInfo(fieldIndex);
#pragma warning restore SerdeExperimentalFieldInfo

                    AddCommand(commands, info);
                }

                static void AddCommand(
                    List<(string Name, string? Summary, string? Description)> commands,
                    ISerdeInfo commandInfo
                )
                {
                    var cmdName = commandInfo.Name;
                    string? summary = null;
                    string? desc = null;
                    foreach (var caseAttr in commandInfo.Attributes)
                    {
                        if (caseAttr is
                            {
                                AttributeType: { Name: nameof(CommandAttribute) },
                                ConstructorArguments: [{ Value: string caseCmdName }],
                                NamedArguments: var namedCaseArgs
                            })
                        {
                            if (IsHidden(namedCaseArgs))
                            {
                                return;
                            }
                            cmdName = caseCmdName;
                            foreach (var namedArg in namedCaseArgs)
                            {
                                if (namedArg is
                                    {
                                        MemberName: nameof(CommandAttribute.Summary),
                                        TypedValue: { Value: string caseSummary }
                                    })
                                {
                                    summary = caseSummary;
                                }
                                if (namedArg is
                                    {
                                        MemberName: nameof(CommandAttribute.Description),
                                        TypedValue: { Value: string caseDesc }
                                    })
                                {
                                    desc = caseDesc.ReplaceLineEndings();
                                }
                            }
                            break;
                        }
                    }
                    commands.Add((cmdName, summary, desc));
                }
            }
        }

        // Help is handled before any declared option is matched, so a command that declares its own
        // -h or --help option is already describing the built-in one.
        if (includeHelp && !options.Any(o => o.Patterns.Any(p => p is "-h" or "--help")))
        {
            options.Add((new[] { "-h", "--help" }, null, "Show help information.", false, false));
        }

        const string Indent = "    ";

        var commandsString = commands.Count == 0
            ? ""
            : $"""
Commands:
{Indent + string.Join(Environment.NewLine + Indent,
    commands.Select(c => $"{c.Name}{c.Summary?.Prepend("  ") ?? ""}"))}
""";

        var argsString = args.Count > 0
            ? $"""
Arguments:
{Indent + string.Join(Environment.NewLine + Indent,
    args.Select(a => $"{a.Name}{a.Description?.Prepend("  ") ?? ""}"))}
"""
            : "";

        var optionsString = options.Count > 0
            ? $"""
Options:
{Indent + string.Join(Environment.NewLine + Indent,
    options.Select(o => $"{string.Join(", ", o.Patterns)}{o.Name?.Map(n => "  " + n + (o.Repeated ? "..." : "")) ?? "" }{o.Description?.Prepend("  ") ?? ""}"))}
"""
            : "";

        var optionsUsageShortString = options.Count > 0
            ? " " + string.Join(" ",
                options.Select(o =>
                {
                    var usage = $"{string.Join(" | ", o.Patterns)}{o.Name?.Map(n => " " + n) ?? "" }";
                    // Required options aren't bracketed, but alternatives still need grouping.
                    usage = o.Required
                        ? o.Patterns.Length > 1 ? $"({usage})" : usage
                        : $"[{usage}]";
                    // A repeated option can be given more than once.
                    return o.Repeated ? usage + "..." : usage;
                }))
            : "";

        string topLevelDesc = "";
        foreach (var attr in targetInfo.Attributes)
        {
            if (attr is { AttributeType: { Name: nameof(CommandAttribute) },
                          ConstructorArguments: [ { Value: string name } ],
                          NamedArguments: var namedArgs })
            {
                foreach (var named in namedArgs)
                {
                    if (named is {
                            MemberName: nameof(CommandAttribute.Summary),
                            TypedValue: { Value: string summary } })
                    {
                        topLevelDesc = Environment.NewLine + summary + Environment.NewLine;
                    }
                    if (named is {
                            MemberName: nameof(CommandAttribute.Description),
                            TypedValue: { Value: string desc } })
                    {
                        topLevelDesc = Environment.NewLine + desc + Environment.NewLine;
                    }
                }
                break;
            }
        }

        var parentCommandInfos = GetParentInfos(rootInfo, targetInfo);

        var topLevelName = string.Join(" ", parentCommandInfos.Select(GetCommandName));

        var argsShortString = args.Count > 0
            ? " " + string.Join(" ", args.Select(a => a.Name))
            : "";

        var remainingString = string.Join(Environment.NewLine + Environment.NewLine,
            ((string[])[ argsString, optionsString, commandsString ]).Where(s => !string.IsNullOrWhiteSpace(s)));

        return $"""
usage: {topLevelName}{optionsUsageShortString}{commandsName?.Map(n => $" <{n}>") ?? ""}{argsShortString}
{topLevelDesc}
{remainingString}

""";

        // Get the chain of ISerdeInfo objects from the root to the target ISerdeInfo.
        static IEnumerable<ISerdeInfo> GetParentInfos(ISerdeInfo rootInfo, ISerdeInfo targetInfo)
        {
            var parentInfos = new List<ISerdeInfo> { rootInfo };
            if (BuildParentInfos(parentInfos, rootInfo, targetInfo))
            {
                return parentInfos;
            }
            throw new InvalidOperationException("Could not find path from root to target.");

            static bool BuildParentInfos(List<ISerdeInfo> parentInfos, ISerdeInfo currentInfo, ISerdeInfo targetInfo)
            {
                // Unwrap nullable types
                if (currentInfo.Kind == InfoKind.Nullable)
                {
#pragma warning disable SerdeExperimentalFieldInfo // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
                    currentInfo = currentInfo.GetFieldInfo(0);
#pragma warning restore SerdeExperimentalFieldInfo // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
                }

                if (currentInfo == targetInfo)
                {
                    return true;
                }
                for (int i = 0; i < currentInfo.FieldCount; i++)
                {
                    var attrs = currentInfo.GetFieldAttributes(i);

                    foreach (var attr in attrs)
                    {
                        if (attr is { AttributeType: { Name: nameof(CommandGroupAttribute) }})
                        {
#pragma warning disable SerdeExperimentalFieldInfo // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
                            var nextInfo = currentInfo.GetFieldInfo(i);
#pragma warning restore SerdeExperimentalFieldInfo // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
                            // Don't push the group itself
                            if (BuildParentInfos(parentInfos, nextInfo, targetInfo))
                            {
                                return true;
                            }
                        }
                        else if (attr is { AttributeType: { Name: nameof(CommandAttribute)}})
                        {
#pragma warning disable SerdeExperimentalFieldInfo // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
                            var nextInfo = currentInfo.GetFieldInfo(i);
#pragma warning restore SerdeExperimentalFieldInfo // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
                            parentInfos.Add(nextInfo);
                            if (BuildParentInfos(parentInfos, nextInfo, targetInfo))
                            {
                                return true;
                            }
                            parentInfos.RemoveAt(parentInfos.Count - 1);
                        }
                    }
                }
                return false;
            }
        }
    }

    /// <summary>
    /// Get the name of a command: the name from its <see cref="CommandAttribute"/>, or the type
    /// name if it has none.
    /// </summary>
    public static string GetCommandName(ISerdeInfo serdeInfo)
    {
        var name = serdeInfo.Name;
        foreach (var attr in serdeInfo.Attributes)
        {
            if (attr is { AttributeType: { Name: nameof(CommandAttribute) },
                          ConstructorArguments: [ { Value: string commandName } ] })
            {
                name = commandName;
                break;
            }
        }
        return name;
    }

    private static bool IsHidden(IList<System.Reflection.CustomAttributeNamedArgument> namedArgs)
    {
        foreach (var namedArg in namedArgs)
        {
            if (namedArg is { MemberName: "Hidden", TypedValue: { Value: true } })
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsRequired(IList<System.Reflection.CustomAttributeData> attrs)
    {
        foreach (var attr in attrs)
        {
            if (attr is { AttributeType: { Name: nameof(System.Runtime.CompilerServices.RequiredMemberAttribute) } })
            {
                return true;
            }
        }
        return false;
    }

    private static string? GetDescription(IList<System.Reflection.CustomAttributeNamedArgument> namedArgs)
    {
        foreach (var namedArg in namedArgs)
        {
            if (namedArg is { MemberName: "Description",
                              TypedValue: { Value: string desc } })
            {
                return desc;
            }
        }
        return null;
    }

}