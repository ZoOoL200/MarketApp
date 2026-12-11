using MarketApp.Cashier.Core.Sales;
using MarketApp.Domain.Enums;

namespace MarketApp.Cashier.Core.Tests;

public sealed class CartAndPaymentTests
{
    private static readonly Guid Store = Guid.NewGuid();
    private static SellableProduct Product(decimal minimum = 1000, decimal available = 5) =>
        new(Guid.NewGuid(), "مساحات", "WP-01", minimum, 3, available);

    [Fact]
    public void Price_starts_empty_and_must_reach_the_minimum()
    {
        var cart = new Cart();
        var line = cart.Add(Product());
        Assert.Null(line.UnitPrice);
        Assert.False(cart.IsValid);
        cart.SetPrice(line, 900);
        Assert.Contains("لا يمكن البيع بأقل من 1,000", line.Problem);
        cart.SetPrice(line, 1000);
        Assert.True(cart.IsValid);
    }

    [Fact]
    public void Scanning_again_adds_a_piece_up_to_the_stock()
    {
        var cart = new Cart();
        var product = Product(available: 2);
        var line = cart.Add(product);
        cart.Add(product);
        cart.SetPrice(line, 1500);
        Assert.Single(cart.Lines);
        Assert.Equal(3000, cart.Total);
        cart.Add(product);
        Assert.Contains("المتاح", line.Problem);
    }

    [Fact]
    public void Products_without_price_or_stock_cannot_be_added()
    {
        Assert.Throws<InvalidOperationException>(() => new Cart().Add(Product(minimum: 0)));
        Assert.Throws<InvalidOperationException>(() => new Cart().Add(Product(available: 0)));
    }

    [Fact]
    public void Sale_carries_price_revision_store_and_payment()
    {
        var cart = new Cart();
        cart.SetPrice(cart.Add(Product()), 1200);
        var sale = cart.ToSale(Store, new PaymentDraft().ToDto(cart.Total));
        Assert.Equal(Store, sale.InventoryLocationId);
        Assert.Equal(3, sale.Lines[0].PriceRevision);
        Assert.Equal(PaymentMethod.Bankak, sale.Payment!.Method);
    }

    [Fact]
    public void Payment_defaults_to_bankak_and_switches_to_cash()
    {
        var payment = new PaymentDraft { BankakReference = " 123 " };
        Assert.Equal("123", payment.ToDto(500).BankakReference);
        payment.Method = PaymentMethod.Cash;
        Assert.NotNull(payment.Problem(500));
        payment.BankakReference = null;
        var dto = payment.ToDto(500);
        Assert.Equal(PaymentMethod.Cash, dto.Method);
        Assert.Null(dto.CashAmount);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(0, false)]
    [InlineData(1000, false)]
    [InlineData(400, true)]
    public void Mixed_needs_a_cash_part_below_the_total(int? cash, bool valid)
    {
        var payment = new PaymentDraft { Method = PaymentMethod.Mixed, CashAmount = cash };
        Assert.Equal(valid, payment.Problem(1000) is null);
        if (valid) Assert.Equal(600, payment.BankakPart(1000));
    }
}
