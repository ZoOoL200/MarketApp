using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;

namespace MarketApp.Web.Components.Shared;

public sealed class DecimalInput<TValue> : InputNumber<TValue>
{
    private bool editing;

    protected override void OnParametersSet()
    {
        base.OnParametersSet();
        var attributes = AdditionalAttributes?.ToDictionary(pair => pair.Key, pair => pair.Value)
            ?? new Dictionary<string, object>();
        attributes["onfocus"] = EventCallback.Factory.Create<FocusEventArgs>(this, () => { editing = true; });
        attributes["onblur"] = EventCallback.Factory.Create<FocusEventArgs>(this, () => { editing = false; });
        AdditionalAttributes = attributes;
    }

    // Show the exact stored value while editing. Formatting must never overwrite the bound decimal.
    protected override string? FormatValueAsString(TValue? value)
    {
        if (value is not decimal number) return base.FormatValueAsString(value);
        var format = editing && decimal.Round(number, 2) != number ? "0.############################" : "F2";
        return number.ToString(format, CultureInfo.InvariantCulture);
    }
}
