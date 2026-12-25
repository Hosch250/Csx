using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

public enum MappingKind
{
    /// <summary>Source text, character by character, except for an "@" that was added to a keyword.</summary>
    Copy,
    /// <summary>A copy for editor features only. It gets no #line directive, so a build reports no errors through it.</summary>
    NameCopy,
    /// <summary>Other text whose errors belong at the source span, such as "Create" for a tag's name.</summary>
    StandIn,
}

/// <summary>A piece of generated text and the .csxm text it stands for.</summary>
public readonly record struct MappedSegment(TextSpan Span, TextSpan Source, MappingKind Kind)
{
    /// <summary>The generated span that corresponds to <see cref="Source"/> character by character, or null.</summary>
    public TextSpan? Copied => Kind == MappingKind.StandIn ? null : TextSpan.FromBounds(Span.End - Source.Length, Span.End);
}

/// <summary>Generated text that knows where its pieces came from. Text outside every segment is synthesized.</summary>
public sealed class MappedText(string text, IReadOnlyList<MappedSegment> segments)
{
    public string Text { get; } = text;
    /// <summary>In order, without overlaps.</summary>
    public IReadOnlyList<MappedSegment> Segments { get; } = segments;

    /// <summary>The .csxm span that a generated one was copied from, or null when any of it wasn't.</summary>
    public TextSpan? ToCopiedSource(TextSpan span)
    {
        foreach (var segment in Segments)
        {
            if (segment.Copied is not { } copied || segment.Span.Start > span.Start || span.End > copied.End) continue;
            // Without the added "@", if the span has it.
            var start = Math.Max(span.Start, copied.Start);
            return new(start - copied.Start + segment.Source.Start, Math.Max(0, span.End - start));
        }
        return null;
    }

    /// <summary>The generated positions that a .csxm position was copied to. A prop's type, for example, has several.</summary>
    public IEnumerable<int> FromSource(int position) =>
        from segment in Segments
        where segment.Source.Start <= position && position <= segment.Source.End
        let copied = segment.Copied
        where copied is not null
        select position - segment.Source.Start + copied.Value.Start;

    /// <summary>The .csxm span for a generated one. Synthesized text maps to the end of what precedes it.</summary>
    public TextSpan ToSource(TextSpan span)
    {
        foreach (var segment in Segments)
            if (segment.Kind == MappingKind.StandIn && segment.Span.Contains(span)) return segment.Source;
        var start = ToSource(span.Start);
        var end = span.IsEmpty ? start : ToSource(span.End - 1) + 1;
        return TextSpan.FromBounds(start, Math.Max(start, end));
    }

    private int ToSource(int position)
    {
        var result = 0;
        foreach (var segment in Segments)
        {
            if (segment.Span.Start > position) break;
            result = Math.Min(segment.Source.Start + position - segment.Span.Start, segment.Source.End);
        }
        return result;
    }

    internal sealed class Builder(string source)
    {
        private readonly StringBuilder _text = new();
        private readonly List<MappedSegment> _segments = [];

        /// <summary>Adds generated text with no counterpart in the source.</summary>
        public Builder Add(string synthesized)
        {
            _text.Append(synthesized);
            return this;
        }

        /// <summary>Copies source text.</summary>
        public Builder AddSource(TextSpan span) => AddSegment(span, source.Substring(span.Start, span.Length), MappingKind.Copy);

        /// <summary>Copies a name, with an "@" if it's a C# keyword.</summary>
        public Builder AddName(TextSpan span)
        {
            // In one piece, because a #line directive between "@" and the name would separate them.
            var name = source.Substring(span.Start, span.Length);
            return AddSegment(span, SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name, MappingKind.Copy);
        }

        /// <summary>Adds generated text whose errors belong at a source position.</summary>
        public Builder AddFor(TextSpan sourceSpan, string generated) => AddSegment(sourceSpan, generated, MappingKind.StandIn);

        private Builder AddSegment(TextSpan sourceSpan, string generated, MappingKind kind)
        {
            if (generated.Length > 0) _segments.Add(new(new(_text.Length, generated.Length), sourceSpan, kind));
            _text.Append(generated);
            return this;
        }

        public Builder Add(MappedText other) => Add(other, new(0, other.Text.Length));

        /// <summary>Copies part of another mapped text, with its mapping.</summary>
        public Builder Add(MappedText other, TextSpan span, bool isName = false)
        {
            var shift = _text.Length - span.Start;
            foreach (var segment in other.Segments)
            {
                if (segment.Span.Intersection(span) is not { IsEmpty: false } part) continue;
                var skipped = part.Start - segment.Span.Start;
                var sourceStart = Math.Min(segment.Source.Start + skipped, segment.Source.End);
                var sourceEnd = part.End == segment.Span.End ? segment.Source.End : Math.Min(sourceStart + part.Length, segment.Source.End);
                _segments.Add(new(new(part.Start + shift, part.Length), TextSpan.FromBounds(sourceStart, sourceEnd),
                    isName ? MappingKind.NameCopy : segment.Kind));
            }
            _text.Append(other.Text, span.Start, span.Length);
            return this;
        }

        public MappedText Build() => new(_text.ToString(), _segments.ToArray());
    }
}
