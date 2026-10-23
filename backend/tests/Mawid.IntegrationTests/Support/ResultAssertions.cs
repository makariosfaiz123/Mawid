using Mawid.Application.Common;

namespace Mawid.IntegrationTests.Support;

public static class ResultAssertions
{
    public static void ShouldFailWith(this Result result, string code)
    {
        result.IsFailure.ShouldBeTrue($"expected failure '{code}' but the call succeeded");
        result.Error!.Code.ShouldBe(code);
    }

    public static T ShouldSucceed<T>(this Result<T> result)
    {
        result.IsSuccess.ShouldBeTrue($"expected success but got '{result.Error?.Code}': {result.Error?.Detail}");
        return result.Value;
    }
}
