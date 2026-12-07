using System.Windows.Controls;
using System.Windows.Input;

namespace MarketApp.Cashier.Views;

public partial class ReceivingView : UserControl, IHasMainInput
{
    public ReceivingView() => InitializeComponent();

    private List<TextBox> Boxes() => SaleView.Descendants<TextBox>(LinesList).Where(b => b.Name == "Received" && b.IsEnabled).ToList();

    /// <summary>F2: the first line not counted yet.</summary>
    public void FocusMain()
    {
        var boxes = Boxes();
        var target = boxes.FirstOrDefault(b => b.Text.Length == 0) ?? boxes.FirstOrDefault();
        if (target is null) return;
        target.Focus(); target.SelectAll();
    }

    /// <summary>Enter moves to the next line.</summary>
    private void ReceivedKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox box) return;
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        var boxes = Boxes();
        int i = boxes.IndexOf(box);
        if (i >= 0 && i + 1 < boxes.Count) { boxes[i + 1].Focus(); boxes[i + 1].SelectAll(); }
        e.Handled = true;
    }
}
