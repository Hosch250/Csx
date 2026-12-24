using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace Csx.Compiler;

/// <summary>A piece of generated text and the .csxm text it stands for.</summary>
internal readonly record struct MappedSegment(TextSpan Span, TextSpan Source);

/// <summary>Generated text that knows where its pieces came from. Text outside every segment is synthesized.</summary>
internal sealed class MappedText(string text, IReadOnlyList<MappedSegment> segments)
{
    public string Text { get; } = text;
    /// <summary>In order, without overlaps.</summary>
    public IReadOnlyList<MappedSegment> Segments { get; } = segments;

    /// <summary>The .csxm span for a generated one. Synthesized text maps to the end of what precedes it.</summary>
    public TextSpan ToSource(TextSpan span)
    {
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
        public Builder AddSource(TextSpan span) => AddFor(span, source.Substring(span.Start, span.Length));

        /// <summary>Adds generated text whose errors belong at a source position.</summary>
        public Builder AddFor(TextSpan sourceSpan, string generated)
        {
            if (generated.Length > 0) _segments.Add(new(new(_text.Length, generated.Length), sourceSpan));
            _text.Append(generated);
            return this;
        }

        public Builder Add(MappedText other) => Add(other, new(0, other.Text.Length));

        /// <summary>Copies part of another mapped text, with its mapping.</summary>
        public Builder Add(MappedText other, TextSpan span)
        {
            var shift = _text.Length - span.Start;
            foreach (var segment in other.Segments)
            {
                if (segment.Span.Intersection(span) is not { IsEmpty: false } part) continue;
                var skipped = part.Start - segment.Span.Start;
                var sourceStart = Math.Min(segment.Source.Start + skipped, segment.Source.End);
                var sourceEnd = Math.Min(sourceStart + part.Length, segment.Source.End);
                _segments.Add(new(new(part.Start + shift, part.Length), TextSpan.FromBounds(sourceStart, sourceEnd)));
            }
            _text.Append(other.Text, span.Start, span.Length);
            return this;
        }

        public MappedText Build() => new(_text.ToString(), _segments.ToArray());
    }
}
