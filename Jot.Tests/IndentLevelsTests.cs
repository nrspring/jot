namespace Jot.Tests;

public class IndentLevelsTests
{
    // Levels of indentation, to colour.
    [Fact]
    public void Levels_of_indentation()
    {
        {
            string Depths(string text) => IndentLevels.Of(text) is { } r ? $"{r.Unit}:" + string.Join(",", r.Depth) : "(none)";
            Equal("json laid out in twos", "2:0,1,1,2,1,0", Depths("{\n  \"a\": 1,\n  \"b\": {\n    \"c\": 2\n  }\n}"));
            Equal("a group's closing line is as deep as its opening one", "2:0,1,2,1,0", Depths("{\n  \"a\": [\n    1\n  ]\n}"));
            Equal("fours are one level each", "4:0,1,2,1,0", Depths("<a>\n    <b>\n        <c/>\n    </b>\n</a>"));
            Equal("a list item starts at its dash and its fields are one level in", "2:0,1,2,3,3,1", Depths("a:\n  items:\n    - name: x\n      cost: 1\n      ok: true\n  tags: []"));
            Equal("a blank line is as deep as the shallower line around it", "2:0,1,0,0,0", Depths("a:\n  b: 1\n\n\nc: 2"));
            Equal("a blank line inside a group goes on with it", "2:0,1,1,1", Depths("a:\n  b: 1\n\n  c: 2"));
            Equal("windows line endings", "2:0,1,0", Depths("a:\r\n  b: 1\r\nc: 2"));
            Equal("nothing indented has nothing to colour", "(none)", Depths("a\nb\nc"));
            Equal("an empty text", "(none)", Depths(""));
            Equal("a very long text isn't coloured", "(none)", Depths(string.Join("\n", Enumerable.Repeat("  x", IndentLevels.MaxLines + 1))));
        }
    }
}
