using MotorDArranque.Core.Results;
using MotorDArranque.Core.Winget;

namespace MotorDArranque.Core.Tests;

public class WingetExitCodesTests
{
    [Fact]
    public void TryGetDescription_KnownCode_ReturnsTrueAndDescription()
    {
        bool found = WingetExitCodes.TryGetDescription(-1978335212, out string description);

        Assert.True(found);
        Assert.Equal("No packages found", description);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4242)]
    [InlineData(int.MinValue)]
    public void TryGetDescription_UnknownCode_ReturnsFalseAndEmptyDescription(int exitCode)
    {
        bool found = WingetExitCodes.TryGetDescription(exitCode, out string description);

        Assert.False(found);
        Assert.Equal(string.Empty, description);
    }

    [Fact]
    public void Describe_KnownCode_ReturnsTableDescription()
    {
        Assert.Equal("Invalid command line arguments", WingetExitCodes.Describe(-1978335230));
    }

    [Fact]
    public void Describe_UnknownCode_FallsBackWithCodeInMessage()
    {
        string description = WingetExitCodes.Describe(4242);

        Assert.Contains("4242", description);
        Assert.False(string.IsNullOrWhiteSpace(description));
    }

    [Fact]
    public void IsSuccess_IsTrueOnlyForZero()
    {
        Assert.True(WingetExitCodes.IsSuccess(0));
        Assert.False(WingetExitCodes.IsSuccess(1));
        Assert.False(WingetExitCodes.IsSuccess(-1978335212));
    }

    [Fact]
    public void FontExitCodes_UseTheWingetHResultPrefix()
    {
        Assert.True(WingetExitCodes.TryGetDescription(-1978335097, out string description));
        Assert.Equal("Failed installing one or more fonts.", description);
        Assert.True(WingetExitCodes.TryGetDescription(-1978335091, out _));
        Assert.False(WingetExitCodes.TryGetDescription(-1979335097, out _));
    }

    [Theory]
    [InlineData(-1978335212, OperationErrorCode.NotFound)]
    [InlineData(-1978335209, OperationErrorCode.NotFound)]
    [InlineData(-1978335179, OperationErrorCode.NotFound)]
    [InlineData(-1978335207, OperationErrorCode.PermissionDenied)]
    [InlineData(-1978335174, OperationErrorCode.PermissionDenied)]
    [InlineData(-1978335210, OperationErrorCode.AmbiguousMatch)]
    [InlineData(-1978335230, OperationErrorCode.InvalidRequest)]
    [InlineData(-1978335227, OperationErrorCode.Cancelled)]
    [InlineData(-1978335126, OperationErrorCode.Cancelled)]
    [InlineData(-1978335135, OperationErrorCode.AlreadyInstalled)]
    [InlineData(-1978335128, OperationErrorCode.ToolFailure)]
    [InlineData(-1978335231, OperationErrorCode.ToolFailure)]
    [InlineData(1, OperationErrorCode.ToolFailure)]
    [InlineData(-1, OperationErrorCode.ToolFailure)]
    public void MapToErrorCode_ClassifiesKnownAndUnknownCodes(int exitCode, OperationErrorCode expected)
    {
        Assert.Equal(expected, WingetExitCodes.MapToErrorCode(exitCode));
    }
}
