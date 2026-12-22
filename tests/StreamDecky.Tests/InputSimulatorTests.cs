using AwesomeAssertions;
using StreamDecky.Helpers;
using Xunit;

namespace StreamDecky.Tests;

public sealed class InputSimulatorTests
{
    [Theory]
    [InlineData('a', false)]
    [InlineData('A', true)]
    public void FindTextKey_ShouldReturnTheLetterKey_WhenTheLayoutHasIt(char c, bool shift)
    {
        InputSimulator.FindTextKey(c).Should().Be(((ushort)'A', shift, false, false));
    }

    [Theory]
    [InlineData('\u2192')] // →
    [InlineData('\u6F22')] // 漢
    [InlineData('\uD83D')] // first half of an emoji
    public void FindTextKey_ShouldReturnNull_WhenNoKeyTypesTheCharacter(char c)
    {
        InputSimulator.FindTextKey(c).Should().BeNull();
    }
}
