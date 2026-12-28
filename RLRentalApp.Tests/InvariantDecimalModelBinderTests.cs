using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Primitives;
using RLRentalApp.Web.ModelBinding;
using Xunit;

namespace RLRentalApp.Tests;

public sealed class InvariantDecimalModelBinderTests
{
    [Theory]
    [InlineData("4500.00", "4500.00")]
    [InlineData("16387.17", "16387.17")]
    [InlineData("1371.49", "1371.49")]
    [InlineData("241.69", "241.69")]
    [InlineData("-45.00", "-45.00")]
    public async Task BindsHtmlNumberInCommaDecimalCulture(string input, string expected)
    {
        var culture = CultureInfo.GetCultureInfo("af-ZA");
        Assert.Equal(",", culture.NumberFormat.NumberDecimalSeparator);
        var context = Context(input, typeof(decimal), culture);
        await new InvariantDecimalModelBinder().BindModelAsync(context);
        // A binder-only test runs before MVC object validation, so entries are still Unvalidated.
        Assert.Equal(0, context.ModelState.ErrorCount);
        Assert.True(context.Result.IsModelSet);
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), Assert.IsType<decimal>(context.Result.Model));
    }

    [Theory]
    [InlineData("4,500")]
    [InlineData("16,387.17")]
    [InlineData("4500,00")]
    [InlineData("1e3")]
    [InlineData("abc")]
    [InlineData("")]
    public async Task RejectsAmbiguousOrInvalidNonNullableAmounts(string input)
    {
        var context = Context(input, typeof(decimal), CultureInfo.GetCultureInfo("af-ZA"));
        await new InvariantDecimalModelBinder().BindModelAsync(context);
        Assert.True(context.ModelState.ErrorCount > 0);
        Assert.False(context.Result.IsModelSet);
    }

    [Fact]
    public async Task EmptyNullableAmountRemainsNull()
    {
        var context = Context("", typeof(decimal?), CultureInfo.GetCultureInfo("af-ZA"));
        await new InvariantDecimalModelBinder().BindModelAsync(context);
        // A binder-only test runs before MVC object validation, so entries are still Unvalidated.
        Assert.Equal(0, context.ModelState.ErrorCount);
        Assert.True(context.Result.IsModelSet);
        Assert.Null(context.Result.Model);
    }

    private static ModelBindingContext Context(string input, Type type, CultureInfo culture)
    {
        var http = new DefaultHttpContext();
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var provider = new FormValueProvider(BindingSource.Form,
            new FormCollection(new Dictionary<string, StringValues> { ["Amount"] = input }), culture);
        var metadata = new EmptyModelMetadataProvider().GetMetadataForType(type);
        return DefaultModelBindingContext.CreateBindingContext(action, provider, metadata, new BindingInfo(), "Amount");
    }
}
