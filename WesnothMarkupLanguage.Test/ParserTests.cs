using System.Linq;
using Xunit;

namespace WesnothMarkupLanguage.Test
{
    public class ParserTests
    {
        private const string Sample = "#textdomain wesnoth-test\r\n[unit_type]\r\n    id=Elvish_Fighter\r\n    name= _\"Fighter\" + \"!\" # display\r\n    description=<<line 1\r\nline 2>>\r\n    [attack]\r\n        damage,number=5,4\r\n    [/attack]\r\n[/unit_type]\r\n";

        [Fact] public void Lossless_round_trip_is_exact() { var tree = WmlParser.Parse(Sample, "unit.cfg"); Assert.False(tree.HasErrors); Assert.Equal(Sample, WmlWriter.Write(tree)); }
        [Fact] public void Editing_ordered_collection_invalidates_lossless_source() { var tree = WmlParser.Parse("[a]\n[/a]\n"); tree.Document.Children.Add(new WmlTag("b")); var output = WmlWriter.Write(tree); Assert.Contains("[b]", output); }
        [Fact] public void Builds_semantic_tree_and_multiple_assignments() { var tag = WmlParser.Parse(Sample).Document.Tags.Single(); Assert.Equal("Elvish_Fighter", tag.GetAttribute("id")); var attack = tag.Tags.Single(); Assert.Equal("5", attack.GetAttribute("damage")); Assert.Equal("4", attack.GetAttribute("number")); }
        [Fact] public void Applies_tag_amendment() { var doc = WmlParser.Parse("[a]\nx=1\n[/a]\n[+a]\nx=2\ny=3\n[/a]\n").Document; var tag = doc.Tags.Single(); Assert.Equal("2", tag.GetAttribute("x")); Assert.Equal("3", tag.GetAttribute("y")); }
        [Fact] public void Reports_mismatched_tags() { var tree = WmlParser.Parse("[a]\n[/b]\n"); Assert.True(tree.HasErrors); Assert.Contains(tree.Diagnostics, d => d.Code == "WML1004"); }
        [Fact] public void Parses_special_values() { var value = WmlValue.Parse("_\"Hello\" + $unit.name + $(1 + 2)"); Assert.Equal(3, value.Components.Count); Assert.Equal(WmlValueComponentKind.Translatable, value.Components[0].Kind); Assert.Equal(WmlValueComponentKind.Variable, value.Components[1].Kind); Assert.Equal(WmlValueComponentKind.Formula, value.Components[2].Kind); }

        [Theory]
        [InlineData("\"a.png\"~CS(2,-1,0):1,\"b.png\":30", "a.png~CS(2,-1,0):1,b.png:30")]
        [InlineData("\"a\"\"b\" \" c\"", "a\"b c")]
        [InlineData("\"one\" two words \"three\"", "onetwo wordsthree")]
        [InlineData("\"sample item\"_1", "sample item_1")]
        [InlineData("_example", "_example")]
        public void Quoted_fragments_and_suffixes_preserve_values_and_round_trip(string expression, string expected)
        {
            string input = "value=" + expression + "\n";
            var tree = WmlParser.Parse(input);
            Assert.False(tree.HasErrors);
            Assert.Equal(expected, Assert.Single(tree.Document.Attributes).Value.Text);
            Assert.Equal(input, WmlWriter.Write(tree));
            var canonical = WmlParser.Parse(WmlWriter.Write(tree.Document));
            Assert.Equal(expected, Assert.Single(canonical.Document.Attributes).Value.Text);
        }

        [Fact] public void Tokenizes_adjacent_tags_with_exact_opening_and_closing_spans()
        {
            const string input = "[outer][redraw][/redraw] [first][/first][second][/second] # trailing\n[/outer]\n";
            var tree = WmlParser.Parse(input, "adjacent.cfg"); var outer = Assert.Single(tree.Document.Tags); var children = outer.Tags.ToList();
            Assert.False(tree.HasErrors); Assert.Equal(new[] { "redraw", "first", "second" }, children.Select(t => t.Name)); Assert.Single(outer.Children.OfType<WmlComment>());
            Assert.Equal(input.IndexOf("[redraw]", System.StringComparison.Ordinal), children[0].Span!.Start); Assert.Equal("[redraw]".Length, children[0].Span!.Length);
            Assert.Equal(input.IndexOf("[/redraw]", System.StringComparison.Ordinal), children[0].ClosingSpan!.Start); Assert.Equal("[/redraw]".Length, children[0].ClosingSpan!.Length);
            Assert.Equal(input.LastIndexOf("[/outer]", System.StringComparison.Ordinal), outer.ClosingSpan!.Start); Assert.Equal(input, WmlWriter.Write(tree));
        }

        [Theory]
        [InlineData("[outer][inner][/inner][/outer]", 1)]
        [InlineData("[a][/a][b][/b]", 2)]
        [InlineData("[a][/a][+a][/a]", 1)]
        public void Preserves_tag_stack_for_same_line_nesting_siblings_and_amendments(string input, int roots)
        {
            var tree = WmlParser.Parse(input); Assert.False(tree.HasErrors); Assert.Equal(roots, tree.Document.Tags.Count()); Assert.All(tree.Document.FindTags("inner"), tag => Assert.NotNull(tag.ClosingSpan));
        }

        [Fact] public void Tokenizes_tag_after_attribute_on_the_same_line()
        {
            const string input = "[part]\nshow_title=yes         [image]\nfile=\"misc/[not-a-tag].png\"\n[/image]\n[/part]\n";
            var tree = WmlParser.Parse(input, "same-line-attribute.cfg"); var part = Assert.Single(tree.Document.Tags); var image = Assert.Single(part.Tags);
            Assert.False(tree.HasErrors); Assert.Equal("yes", part.GetAttribute("show_title")); Assert.Equal("image", image.Name); Assert.Equal("misc/[not-a-tag].png", image.GetAttribute("file"));
            Assert.Equal(input.IndexOf("[image]", System.StringComparison.Ordinal), image.Span!.Start); Assert.Equal(input, WmlWriter.Write(tree));
        }

        [Fact] public void Does_not_tokenize_tags_inside_comments()
        {
            const string input = "[side]\n# this [ai] tag is only prose\n[ai]\n[/ai]\n[/side]\n";
            var tree = WmlParser.Parse(input, "comment-tag.cfg"); var side = Assert.Single(tree.Document.Tags);
            Assert.False(tree.HasErrors); Assert.Equal("side", side.Name); Assert.Equal("ai", Assert.Single(side.Tags).Name); Assert.Single(side.Children.OfType<WmlComment>());
        }

        [Fact] public void Parses_macro_calls_with_trailing_comments()
        {
            const string input = "[scenario]\n{SCENARIO_MUSIC wanderer.ogg} # No story text\n{DEFENSE_ANIM \"defend.png\" \"base.png\" {SOUND_LIST:HUMAN_HIT} }\n[/scenario]\n";
            var tree = WmlParser.Parse(input, "macro-comments.cfg"); var scenario = Assert.Single(tree.Document.Tags);
            Assert.False(tree.HasErrors); Assert.Equal(new[] { "SCENARIO_MUSIC wanderer.ogg", "DEFENSE_ANIM \"defend.png\" \"base.png\" {SOUND_LIST:HUMAN_HIT} " }, scenario.Children.OfType<WmlMacroCall>().Select(call => call.Expression).ToArray());
        }

        [Fact] public void Parses_multiline_grouped_macro_calls_as_one_statement()
        {
            const string input = "[event]\n{REPEAT 12 (\n    [set_variable]\n        name=alpha\n        add=1\n    [/set_variable]\n)}\n[/event]\n";
            var tree = WmlParser.Parse(input, "multiline-macro.cfg"); var action = Assert.Single(tree.Document.Tags); var call = Assert.Single(action.Children.OfType<WmlMacroCall>());
            Assert.False(tree.HasErrors); Assert.Contains("[set_variable]", call.Expression); Assert.Equal(input, WmlWriter.Write(tree));
        }

        [Fact] public void Skips_semantic_validation_inside_macro_definitions()
        {
            const string input = "#define GENERATED_TAG NAME VALUE\n    {NAME}_{VALUE}_start_time=0\n    [{NAME}_{VALUE}_frame]\n    [/{NAME}_{VALUE}_frame]\n#enddef\n[unit_type]\nid=Generated\n[/unit_type]\n";
            var tree = WmlParser.Parse(input, "macro-body.cfg");
            Assert.False(tree.HasErrors); Assert.Equal("Generated", Assert.Single(tree.Document.Tags).GetAttribute("id")); Assert.Contains(tree.Document.Children.OfType<WmlDirective>(), directive => directive.Name == "define");
        }

        [Fact] public void Same_line_mismatch_uses_the_individual_closing_token_span()
        {
            const string input = "[outer][inner][/outer]"; var tree = WmlParser.Parse(input, "mismatch.cfg"); var diagnostic = Assert.Single(tree.Diagnostics, d => d.Code == "WML1004");
            Assert.Equal(input.IndexOf("[/outer]", System.StringComparison.Ordinal), diagnostic.Span.Start); Assert.Equal("[/outer]".Length, diagnostic.Span.Length);
            Assert.Null(Assert.Single(tree.Document.Tags).ClosingSpan); Assert.Null(new WmlTag("canonical").ClosingSpan);
        }

        [Fact] public void Parses_multiline_concatenated_attribute_components_and_span()
        {
            const string input = "[message]\n    message= _ \"first\" + # translator note\n        _ \"second\" +\n        \"!\" + $unit.name +\n        $(1 + 2)\n[/message]\n";
            var tree = WmlParser.Parse(input, "continuation.cfg"); var attribute = Assert.Single(Assert.Single(tree.Document.Tags).Attributes);
            Assert.False(tree.HasErrors); Assert.Equal("firstsecond!$unit.name$(1 + 2)", attribute.Value.Text); Assert.Equal(5, attribute.Value.Components.Count);
            int start = input.IndexOf("message=", System.StringComparison.Ordinal), end = input.IndexOf("\n[/message]", System.StringComparison.Ordinal);
            Assert.Equal(start, attribute.Span!.Start); Assert.Equal(end - start, attribute.Span!.Length); Assert.Equal(2, attribute.Span!.Line); Assert.Equal(5, attribute.Span!.Column);
            Assert.Equal(input, WmlWriter.Write(tree));
        }

        [Fact] public void Parses_multiple_untranslated_continuations_with_optional_whitespace_and_comments()
        {
            const string input = "value=\"a\"+\n \"b\" +   # keep reading\n $suffix\n";
            var tree = WmlParser.Parse(input); var attribute = Assert.Single(tree.Document.Attributes);
            Assert.False(tree.HasErrors); Assert.Equal("ab$suffix", attribute.Value.Text); Assert.Equal(3, attribute.Value.Components.Count);
        }

        [Fact] public void First_additive_tag_creates_an_ordinary_base_with_lossless_spans_and_children()
        {
            const string input = "[unit][+modifications] # created from additive\n[object]\nid=probe\n[/object][/modifications][/unit]\n";
            var tree = WmlParser.Parse(input, "additive.cfg"); var unit = Assert.Single(tree.Document.Tags); var modifications = Assert.Single(unit.Tags); var item = Assert.Single(modifications.Tags);
            Assert.False(tree.HasErrors); Assert.Equal("modifications", modifications.Name); Assert.False(modifications.IsAmendment); Assert.Equal("probe", item.GetAttribute("id")); Assert.Single(modifications.Children.OfType<WmlComment>());
            Assert.Equal(input.IndexOf("[+modifications]", System.StringComparison.Ordinal), modifications.Span!.Start); Assert.Equal("[+modifications]".Length, modifications.Span!.Length);
            Assert.Equal(input.IndexOf("[/modifications]", System.StringComparison.Ordinal), modifications.ClosingSpan!.Start); Assert.DoesNotContain(tree.Diagnostics, d => d.Code == "WML1010");
            Assert.Equal(input, WmlWriter.Write(tree)); Assert.DoesNotContain("[+modifications]", WmlWriter.Write(tree.Document));
        }

        [Fact] public void Later_additive_tags_merge_into_the_created_or_existing_base()
        {
            const string input = "[unit]\n[+modifications]\nstate=first\n[one][/one]\n[/modifications]\n[+modifications]\nstate=second\nextra=yes\n[two][/two]\n# retained\n[/modifications]\n[/unit]\n";
            var tree = WmlParser.Parse(input); var modifications = Assert.Single(Assert.Single(tree.Document.Tags).Tags);
            Assert.False(tree.HasErrors); Assert.False(modifications.IsAmendment); Assert.Equal("second", modifications.GetAttribute("state")); Assert.Equal("yes", modifications.GetAttribute("extra"));
            Assert.Equal(new[] { "one", "two" }, modifications.Tags.Select(t => t.Name)); Assert.Single(modifications.Children.OfType<WmlComment>()); Assert.DoesNotContain(tree.Diagnostics, d => d.Code == "WML1010");
        }
    }
}
