using Bennewitz.Ninja.CodeQuality.Rules;
using Microsoft.CodeAnalysis;

namespace CodeQuality.Tests.Rules;

/// <summary>
/// BNCQ1017 fires where a stream is moved to its end after the writer over it is made, and not where
/// the encoding has no mark, the stream was past its start or empty, or the move goes elsewhere.
/// </summary>
public sealed class WriterBeforeSeekTests
{
    private static Task Run(string body) =>
        RuleTest<WriterBeforeSeekAnalyzer>.Run($$"""
            using System;
            using System.IO;
            using System.Text;

            public sealed class Journal
            {
                private static readonly Encoding Unmarked = new UTF8Encoding(false);
                private static readonly Encoding Marked = new UTF8Encoding(true);
                private Encoding? _detected;
                private StreamWriter? _writer;

                public void Detect(Encoding found) => _detected = found;

                public void Append(string path, Encoding given, Stream stream, byte[] buffer)
                {
                    {{body}}
                }

                public void Close() => _writer?.Dispose();
            }
            """);

    private const string Opened = "using var file = new FileStream(path, FileMode.OpenOrCreate);";

    /// <summary>Each spelling of the move, measured to leave a mark inside the text.</summary>
    [Theory]
    [InlineData("writer.BaseStream.{|BNCQ1017:Seek|}(0, SeekOrigin.End);")]
    [InlineData("file.{|BNCQ1017:Seek|}(0, SeekOrigin.End);")]
    [InlineData("writer.BaseStream.{|BNCQ1017:Position|} = writer.BaseStream.Length;")]
    [InlineData("file.{|BNCQ1017:Position|} = file.Length;")]
    [InlineData("writer.AutoFlush = true; file.{|BNCQ1017:Seek|}(0, SeekOrigin.End);")]
    [InlineData("if (file.CanSeek) { file.{|BNCQ1017:Seek|}(0, SeekOrigin.End); }")]
    public Task Each_move_to_the_end_after_the_writer_fires(string move) =>
        Run($"{Opened} using var writer = new StreamWriter(file, Encoding.UTF8); {move} writer.WriteLine(path);");

    /// <summary>Each way the writer and its stream may be written.</summary>
    [Theory]
    [InlineData("using (var file = File.Open(path, FileMode.OpenOrCreate)) using (var writer = new StreamWriter(file, Encoding.UTF8)) { writer.BaseStream.{|BNCQ1017:Seek|}(0, SeekOrigin.End); }")]
    [InlineData("using var writer = new StreamWriter(File.OpenWrite(path), Encoding.UTF8); writer.BaseStream.{|BNCQ1017:Seek|}(0, SeekOrigin.End);")]
    [InlineData("using var writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true }; stream.{|BNCQ1017:Seek|}(0, SeekOrigin.End);")]
    [InlineData("_writer = new StreamWriter(stream, Encoding.UTF8); _writer.BaseStream.{|BNCQ1017:Seek|}(0, SeekOrigin.End);")]
    [InlineData("using (stream) { using var writer = new StreamWriter(stream, Encoding.UTF8, 1024, leaveOpen: true); stream.{|BNCQ1017:Seek|}(0, SeekOrigin.End); }")]
    [InlineData("if (stream.Length > 0) { using var writer = new StreamWriter(stream, Encoding.UTF8); stream.{|BNCQ1017:Seek|}(0, SeekOrigin.End); }")]
    public Task Each_way_to_hold_the_writer_fires(string body) => Run(body);

    /// <summary>An encoding that has a mark, or that the source does not show to have none.</summary>
    [Theory]
    [InlineData("Encoding.Unicode")]
    [InlineData("Encoding.BigEndianUnicode")]
    [InlineData("Encoding.UTF32")]
    [InlineData("new UTF8Encoding(true)")]
    [InlineData("new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)")]
    [InlineData("new UnicodeEncoding()")]
    [InlineData("new UTF32Encoding()")]
    [InlineData("given")]
    [InlineData("_detected")]
    [InlineData("_detected ?? new UTF8Encoding(false)")]
    [InlineData("path.Length > 3 ? Encoding.ASCII : given")]
    [InlineData("Marked")]
    public Task An_encoding_that_may_have_a_mark_fires(string encoding) =>
        Run($"{Opened} using var writer = new StreamWriter(file, {encoding}); file.{{|BNCQ1017:Seek|}}(0, SeekOrigin.End);");

    /// <summary>Each encoding measured to have no mark.</summary>
    [Theory]
    [InlineData("null")]
    [InlineData("Encoding.ASCII")]
    [InlineData("Encoding.Latin1")]
    [InlineData("Encoding.Default")]
    [InlineData("new UTF8Encoding()")]
    [InlineData("new UTF8Encoding(false)")]
    [InlineData("new UnicodeEncoding(false, false)")]
    [InlineData("new UTF32Encoding(false, byteOrderMark: false)")]
    [InlineData("new ASCIIEncoding()")]
    [InlineData("Unmarked")]
    [InlineData("path.Length > 3 ? Encoding.ASCII : Unmarked")]
    public Task An_encoding_with_no_mark_stays_silent(string encoding) =>
        Run($"{Opened} using var writer = new StreamWriter(file, {encoding}); file.Seek(0, SeekOrigin.End);");

    [Theory]
    [InlineData("using var writer = new StreamWriter(file);")]
    [InlineData("using var writer = new StreamWriter(file, leaveOpen: true);")]
    [InlineData("Encoding encoding = new UTF8Encoding(false); using var writer = new StreamWriter(file, encoding);")]
    public Task No_encoding_and_a_local_with_no_mark_stay_silent(string made) =>
        Run($"{Opened} {made} file.Seek(0, SeekOrigin.End);");

    /// <summary>The fix, and every other stream that was past its start, or empty, as the writer was made.</summary>
    [Theory]
    [InlineData("using var file = new FileStream(path, FileMode.OpenOrCreate); file.Seek(0, SeekOrigin.End); using var writer = new StreamWriter(file, Encoding.UTF8); writer.WriteLine(path);")]
    [InlineData("using var file = new FileStream(path, FileMode.OpenOrCreate); file.Position = file.Length; using var writer = new StreamWriter(file, Encoding.UTF8); file.Seek(0, SeekOrigin.End);")]
    [InlineData("using var file = new FileStream(path, FileMode.OpenOrCreate); file.Read(buffer, 0, 4); using var writer = new StreamWriter(file, Encoding.UTF8); file.Seek(0, SeekOrigin.End);")]
    [InlineData("using var file = new FileStream(path, FileMode.Append); using var writer = new StreamWriter(file, Encoding.UTF8); file.Seek(0, SeekOrigin.End);")]
    [InlineData("using var file = new FileStream(path, FileMode.Create); using var writer = new StreamWriter(file, Encoding.UTF8); file.Seek(0, SeekOrigin.End);")]
    [InlineData("using var file = File.Create(path); using var writer = new StreamWriter(file, Encoding.UTF8); file.Seek(0, SeekOrigin.End);")]
    [InlineData("using var memory = new MemoryStream(); using var writer = new StreamWriter(memory, Encoding.UTF8); memory.Seek(0, SeekOrigin.End);")]
    [InlineData("using var writer = new StreamWriter(path, append: true, Encoding.UTF8); writer.BaseStream.Seek(0, SeekOrigin.End);")]
    public Task A_stream_past_its_start_or_empty_stays_silent(string body) => Run(body);

    /// <summary>A move elsewhere, one after a write, and one of another stream.</summary>
    [Theory]
    [InlineData("writer.Write(path); writer.Flush(); file.Position = 0; file.Read(buffer, 0, 4);")]
    [InlineData("file.Seek(0, SeekOrigin.Begin);")]
    [InlineData("file.Position = 0; file.Seek(0, SeekOrigin.End);")]
    [InlineData("writer.Write(path); writer.Flush(); file.Seek(0, SeekOrigin.End);")]
    [InlineData("file.SetLength(0); file.Seek(0, SeekOrigin.End);")]
    [InlineData("stream.Seek(0, SeekOrigin.End);")]
    [InlineData("writer.WriteLine(path);")]
    public Task Another_move_or_one_after_a_write_stays_silent(string after) =>
        Run($"{Opened} using var writer = new StreamWriter(file, Encoding.UTF8); {after}");

    /// <summary>
    /// The site the rule began from, in this repository's own names: the encoding is detected, and a
    /// constant with no mark stands in until it is.
    /// </summary>
    [Fact]
    public Task The_real_site_fires_at_the_Seek() =>
        RuleTest<WriterBeforeSeekAnalyzer>.Run("""
            using System.Collections.Generic;
            using System.IO;
            using System.Text;

            public sealed class Appender
            {
                private Encoding? _found;

                public void Found(Encoding encoding) => _found = encoding;

                public void Add(string path, IEnumerable<string> lines)
                {
                    using var file = File.Open(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
                    using var writer = new StreamWriter(file, _found ?? new UTF8Encoding(false));
                    writer.BaseStream.{|BNCQ1017:Seek|}(0, SeekOrigin.End);
                    foreach (string line in lines)
                    {
                        writer.WriteLine(line);
                    }
                }
            }
            """);

    [Fact]
    public Task Generated_code_is_not_analyzed() =>
        RuleTest<WriterBeforeSeekAnalyzer>.Run("""
            // <auto-generated/>
            using System.IO;
            using System.Text;
            public static class S { public static void Add(Stream s) { var w = new StreamWriter(s, Encoding.UTF8); s.Seek(0, SeekOrigin.End); } }
            """);

    /// <summary>A compilation that cannot name <c>StreamWriter</c> registers nothing.</summary>
    [Fact]
    public async Task Without_StreamWriter_the_rule_registers_nothing()
    {
        const string Source = """
            using System.IO;
            using System.Text;
            public static class S { public static void Add(Stream s) { var w = new StreamWriter(s, Encoding.UTF8); s.Seek(0, SeekOrigin.End); } }
            """;

        Plain.Run inert = await Plain.Analyze(new WriterBeforeSeekAnalyzer(), Source, []);
        Plain.Run control = await Plain.Analyze(new WriterBeforeSeekAnalyzer(), Source, await Plain.Net80());

        Assert.Equal(0, inert.Registrations);
        Assert.Empty(inert.Diagnostics);
        Assert.Empty(control.Errors);
        Assert.True(control.Registrations > 0, "In scope, the rule registered nothing, so a zero proves nothing.");
        Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(control.Diagnostics).Severity);
    }
}
