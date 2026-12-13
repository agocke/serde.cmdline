using System;
using System.Collections.Generic;
using Spectre.Console.Testing;
using Xunit;

namespace Serde.CmdLine.Test;

public sealed partial class RepeatedOptionTests
{
    [Fact]
    public void CollectsEveryOccurrence()
    {
        string[] testArgs = [ "-f", "key=value", "--field", "key2=value2" ];
        var cmd = CmdLine.ParseRaw<SetCommand>(testArgs);
        Assert.Equal([ "key=value", "key2=value2" ], cmd.Fields);
    }

    [Fact]
    public void SingleOccurrence()
    {
        var cmd = CmdLine.ParseRaw<SetCommand>([ "-f", "a" ]);
        Assert.Equal([ "a" ], cmd.Fields);
    }

    [Fact]
    public void NoOccurrencesUsesInitializer()
    {
        var cmd = CmdLine.ParseRaw<SetCommand>([]);
        Assert.Empty(cmd.Fields);
    }

    [Fact]
    public void NoOccurrencesIsNull()
    {
        var cmd = CmdLine.ParseRaw<NullableCommand>([]);
        Assert.Null(cmd.Includes);
    }

    [Fact]
    public void RequiredMissing()
    {
        Assert.Throws<ArgumentSyntaxException>(() => CmdLine.ParseRaw<RequiredCommand>([]));
    }

    [Fact]
    public void InterleavedWithOtherOptionsAndParameters()
    {
        string[] testArgs = [ "-f", "a", "target", "-v", "--field", "b", "-o", "out", "-f", "c" ];
        var cmd = CmdLine.ParseRaw<SetCommand>(testArgs);
        Assert.Equal([ "a", "b", "c" ], cmd.Fields);
        Assert.True(cmd.Verbose);
        Assert.Equal("out", cmd.Output);
        Assert.Equal("target", cmd.Target);
    }

    [Fact]
    public void ValueMayStartWithDash()
    {
        var cmd = CmdLine.ParseRaw<SetCommand>([ "-f", "-v", "-f", "--" ]);
        Assert.Equal([ "-v", "--" ], cmd.Fields);
        Assert.Null(cmd.Verbose);
    }

    [Fact]
    public void AfterEndOfOptionsIsParameter()
    {
        var cmd = CmdLine.ParseRaw<SetCommand>([ "-f", "a", "--", "-f" ]);
        Assert.Equal([ "a" ], cmd.Fields);
        Assert.Equal("-f", cmd.Target);
    }

    [Fact]
    public void MissingValue()
    {
        var ex = Assert.Throws<ArgumentSyntaxException>(() => CmdLine.ParseRaw<SetCommand>([ "-f", "a", "-f" ]));
        Assert.Equal("Option '-f' requires a value.", ex.Message);
    }

    [Fact]
    public void ParsesElementType()
    {
        var cmd = CmdLine.ParseRaw<NullableCommand>([ "-n", "1", "-n", "2" ]);
        Assert.Equal([ 1, 2 ], cmd.Numbers);
    }

    [Fact]
    public void BetweenVariadicValues()
    {
        string[] testArgs = [ "a.txt", "-i", "x", "b.txt", "-i", "y" ];
        var cmd = CmdLine.ParseRaw<VariadicCommand>(testArgs);
        Assert.Equal([ "a.txt", "b.txt" ], cmd.Files);
        Assert.Equal([ "x", "y" ], cmd.Includes);
    }

    [Fact]
    public void ParentOptionAroundSubCommand()
    {
        string[] testArgs = [ "-D", "a", "build", "-D", "b", "-t", "x", "-D", "c", "-t", "y" ];
        var cmd = CmdLine.ParseRaw<TopCommand>(testArgs);
        Assert.Equal([ "a", "b", "c" ], cmd.Defines);
        var build = Assert.IsType<SubCommand.Build>(cmd.SubCommand);
        Assert.Equal([ "x", "y" ], build.Targets);
    }

    [Fact]
    public void ParentOptionInsideSubCommandVariadic()
    {
        string[] testArgs = [ "add", "a.txt", "-D", "x", "b.txt", "-D", "y" ];
        var cmd = CmdLine.ParseRaw<TopCommand>(testArgs);
        Assert.Equal([ "x", "y" ], cmd.Defines);
        var add = Assert.IsType<SubCommand.Add>(cmd.SubCommand);
        Assert.Equal([ "a.txt", "b.txt" ], add.Files);
    }

    [Fact]
    public void ParentOptionBeforeAndInsideSubCommandVariadic()
    {
        // The first -D is held by Add's loop, the second by its variadic parameter. Both must
        // reach TopCommand in command-line order.
        string[] testArgs = [ "add", "-D", "a", "a.txt", "-D", "b" ];
        var cmd = CmdLine.ParseRaw<TopCommand>(testArgs);
        Assert.Equal([ "a", "b" ], cmd.Defines);
        var add = Assert.IsType<SubCommand.Add>(cmd.SubCommand);
        Assert.Equal([ "a.txt" ], add.Files);
    }

    [Fact]
    public void ParentOptionValueLooksLikeChildListOption()
    {
        // "-i" is the value of the parent's -o, not Add's -i.
        string[] testArgs = [ "add", "a.txt", "-o", "-i" ];
        var cmd = CmdLine.ParseRaw<TopCommand>(testArgs);
        Assert.Equal("-i", cmd.Output);
        var add = Assert.IsType<SubCommand.Add>(cmd.SubCommand);
        Assert.Empty(add.Includes);
        Assert.Equal([ "a.txt" ], add.Files);
    }

    [Fact]
    public void ParentOptionValueLooksLikeChildOption()
    {
        // "-f" is the value of the parent's -o, not Add's -f.
        string[] testArgs = [ "add", "a.txt", "-o", "-f" ];
        var cmd = CmdLine.ParseRaw<TopCommand>(testArgs);
        Assert.Equal("-f", cmd.Output);
        var add = Assert.IsType<SubCommand.Add>(cmd.SubCommand);
        Assert.False(add.Force);
    }

    [Fact]
    public void NullableBoolCollectionIsRejected()
    {
        Assert.Throws<InvalidOperationException>(() => CmdLine.ParseRaw<NullableBoolListCommand>([ "-v", "x" ]));
    }

    [Fact]
    public void BoolCollectionIsRejected()
    {
        Assert.Throws<InvalidOperationException>(() => CmdLine.ParseRaw<BoolListCommand>([ "-v" ]));
    }

    [Fact]
    public void HelpShowsRepeatedOption()
    {
        var help = CmdLine.GetHelpText(SerdeInfoProvider.GetDeserializeInfo<RequiredCommand>());
        var text = """
usage: RequiredCommand (-i | --include <include>)... [-x <exclude>]...

Options:
    -i, --include  <include>...  Paths to include.
    -x  <exclude>...

""";
        Assert.Equal(text.NormalizeLineEndings(), help.NormalizeLineEndings());
    }

    [GenerateDeserialize]
    private sealed partial record SetCommand
    {
        [CommandOption("-f|--field")]
        public List<string> Fields { get; init; } = [];

        [CommandOption("-v|--verbose")]
        public bool? Verbose { get; init; }

        [CommandOption("-o|--output")]
        public string? Output { get; init; }

        [CommandParameter(0, "target")]
        public string? Target { get; init; }
    }

    [GenerateDeserialize]
    private sealed partial record NullableCommand
    {
        [CommandOption("-i|--include")]
        public List<string>? Includes { get; init; }

        [CommandOption("-n")]
        public List<int>? Numbers { get; init; }
    }

    [GenerateDeserialize]
    private sealed partial record RequiredCommand
    {
        [CommandOption("-i|--include", Description = "Paths to include.")]
        public required List<string> Include { get; init; }

        [CommandOption("-x")]
        public List<string>? Exclude { get; init; }
    }

    [GenerateDeserialize]
    private sealed partial record VariadicCommand
    {
        [CommandOption("-i|--include")]
        public List<string> Includes { get; init; } = [];

        [CommandParameter(0, "files")]
        public required List<string> Files { get; init; }
    }

    [GenerateDeserialize]
    private sealed partial record BoolListCommand
    {
        [CommandOption("-v")]
        public List<bool>? Verbose { get; init; }
    }

    [GenerateDeserialize]
    private sealed partial record NullableBoolListCommand
    {
        [CommandOption("-v")]
        public List<bool?>? Verbose { get; init; }
    }

    [GenerateDeserialize]
    private sealed partial record TopCommand
    {
        [CommandOption("-D|--define")]
        public List<string> Defines { get; init; } = [];

        [CommandOption("-o|--output")]
        public string? Output { get; init; }

        [CommandGroup("command")]
        public SubCommand? SubCommand { get; init; }
    }

    [GenerateDeserialize]
    private abstract partial record SubCommand
    {
        private SubCommand() { }

        [Command("build")]
        public sealed partial record Build : SubCommand
        {
            [CommandOption("-t|--target")]
            public List<string> Targets { get; init; } = [];
        }

        [Command("add")]
        public sealed partial record Add : SubCommand
        {
            [CommandOption("-i|--include")]
            public List<string> Includes { get; init; } = [];

            [CommandOption("-f|--force")]
            public bool Force { get; init; } = false;

            [CommandParameter(0, "files")]
            public required List<string> Files { get; init; }
        }
    }
}
