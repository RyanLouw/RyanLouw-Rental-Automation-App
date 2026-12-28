using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace RLRentalApp.Web.ModelBinding;

/// <summary>HTML number inputs post invariant numeric strings, regardless of the host's culture.
/// Parse decimals without thousands separators to avoid silently turning 4,500 into 4500 or 4.500.
/// JSON input formatters are not affected.</summary>
public sealed class InvariantDecimalModelBinder : IModelBinder
{
    private const NumberStyles Styles = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite |
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

    public Task BindModelAsync(ModelBindingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var value = context.ValueProvider.GetValue(context.ModelName);
        if (value == ValueProviderResult.None)
            return Task.CompletedTask;

        context.ModelState.SetModelValue(context.ModelName, value);
        var text = value.FirstValue;
        if (string.IsNullOrWhiteSpace(text))
        {
            if (context.ModelMetadata.IsReferenceOrNullableType)
                context.Result = ModelBindingResult.Success(null);
            else
                context.ModelState.TryAddModelError(context.ModelName, "Enter an amount.");
        }
        else if (value.Length == 1 && decimal.TryParse(text, Styles, CultureInfo.InvariantCulture, out var amount))
        {
            context.Result = ModelBindingResult.Success(amount);
        }
        else
        {
            context.ModelState.TryAddModelError(context.ModelName,
                "Enter a valid amount using a decimal point, for example 1234.56, without thousands separators.");
        }

        return Task.CompletedTask;
    }
}

public sealed class InvariantDecimalModelBinderProvider : IModelBinderProvider
{
    private static readonly InvariantDecimalModelBinder Binder = new();

    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Metadata.UnderlyingOrModelType == typeof(decimal) &&
               context.BindingInfo.BindingSource?.IsGreedy != true
            ? Binder : null;
    }
}
