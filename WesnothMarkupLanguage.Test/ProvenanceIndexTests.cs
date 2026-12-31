using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace WesnothMarkupLanguage.Test
{
    public class ProvenanceIndexTests
    {
        [Fact]
        public async Task Nested_and_adjacent_expansions_match_a_linear_scan_for_every_span()
        {
            var options = new WmlPreprocessorOptions();
            options.Defines["A"] = "a";
            options.Defines["B"] = "b";
            options.Defines["LONG"] = "long";
            options.Defines["DEEP"] = "{LONG}";
            options.Defines["OPEN"] = "[child]";
            options.Defines["CLOSE"] = "[/child]";
            options.Defines["EVENT"] = "[event]\ntie={A}{B}\nshorter={LONG}{B}\ndeeper={A}{DEEP}\n{OPEN}{CLOSE}\n[/event]";
            string input = string.Concat(Enumerable.Repeat("{EVENT}\n", 31));
            var result = await WmlPreprocessor.ProcessAsync(input, options, "probe.cfg");

            Assert.False(result.HasErrors);
            Assert.Equal(31, result.Syntax.Document.Tags.Count());
            var first = result.Syntax.Document.Tags.First();
            Assert.Equal(new[] { "A", "B", "LONG" }, first.Attributes.Select(a => a.Provenance!.ExpansionChain.Last().MacroSymbol));
            var child = Assert.Single(first.Tags);
            Assert.Equal("OPEN", child.Provenance!.ExpansionChain.Last().MacroSymbol);
            Assert.Equal("CLOSE", child.ClosingProvenance!.ExpansionChain.Last().MacroSymbol);
            Assert.All(result.Syntax.Document.Children, CheckNode);

            void CheckNode(WmlNode node)
            {
                Assert.Same(LinearMatch(result, node.Span!), node.Provenance);
                if (node is WmlTag tag)
                {
                    Assert.Same(LinearMatch(result, tag.ClosingSpan!), tag.ClosingProvenance);
                    Assert.All(tag.Children, CheckNode);
                }
            }
        }

        [Fact]
        public async Task Parser_errors_and_zero_length_open_tag_diagnostics_match_a_linear_scan()
        {
            var options = new WmlPreprocessorOptions();
            options.Defines["BAD"] = ")";
            options.Defines["UNCLOSED"] = "[unclosed]";
            options.Defines["OUTER"] = "{BAD}\n{UNCLOSED}";
            var result = await WmlPreprocessor.ProcessAsync("{OUTER}\n", options, "probe.cfg");

            var errors = result.Syntax.Diagnostics;
            Assert.Equal(2, errors.Count);
            Assert.Equal(0, Assert.Single(errors, d => d.Code == "WML1003").Span.Length);
            Assert.All(errors, error =>
            {
                Assert.Same(LinearMatch(result, error.Span), error.Provenance);
                Assert.Equal(2, error.Provenance!.ExpansionChain.Count);
            });
        }

        private static WmlExpansionProvenance? LinearMatch(WmlPreprocessorResult result, WmlSourceSpan span)
            => result.SourceMap
                .Where(entry => entry.Provenance != null && entry.OutputLength > 0 &&
                    entry.OutputStart < span.Start + Math.Max(1, span.Length) &&
                    entry.OutputStart + entry.OutputLength > span.Start)
                .OrderByDescending(entry => entry.Provenance!.ExpansionChain.Count)
                .ThenBy(entry => entry.OutputLength)
                .FirstOrDefault()?.Provenance;
    }
}
