using Api.Infrastructure.Extensions;

namespace ApiTests;

public class ChildModeGuardTests
{
    [Theory]
    [InlineData("GET", "v1/tenant/kids/{childId}/item", false, "c1", "c1", null)]
    [InlineData("GET", "v1/tenant/kids/{childId}/item", false, "c1", "c2", "child_mode_restricted")]
    [InlineData("POST", "v1/tenant/kids/{childId}/friend-code", true, "c1", "c1", "parent_only")]
    [InlineData("GET", "v1/tenant/kids", true, "c1", null, "parent_only")]
    [InlineData("POST", "v1/tenant/kids/pin/verify", false, "c1", null, null)]
    [InlineData("POST", "v1/tenant/item/upload-url", false, "c1", null, null)]
    [InlineData("GET", "v1/tenant/item", false, "c1", null, "child_mode_restricted")]
    [InlineData("POST", "v1/tenant/cart/line", false, "c1", null, "child_mode_restricted")]
    [InlineData("GET", "v1/catalog/product/{id}", false, "c1", null, "child_mode_restricted")]
    public void Decide(string method, string pattern, bool parentOnly, string header, string? route, string? expected) =>
        Assert.Equal(expected, ChildModeGuard.Decide(method, pattern, parentOnly, header, route));
}
