using NUnit.Framework;
using StatisticsAnalysisTool.Aodp;

namespace StatisticsAnalysisTool.UnitTests.Aodp;

[TestFixture]
public class AodpPayloadBuilderTests
{
    private const string OrderJson =
        "{\"Id\":1,\"UnitPriceSilver\":10000,\"TotalPriceSilver\":20000,\"Amount\":2,\"Tier\":4,\"IsFinished\":false," +
        "\"AuctionType\":\"offer\",\"HasBuyerFetched\":false,\"HasSellerFetched\":false,\"SellerCharacterId\":\"x\"," +
        "\"SellerName\":\"Someone\",\"BuyerCharacterId\":null,\"BuyerName\":null,\"ItemTypeId\":\"T4_BAG\"," +
        "\"ItemGroupTypeId\":\"T4_BAG\",\"EnchantmentLevel\":0,\"QualityLevel\":1,\"Expires\":\"2026-12-30T00:00:00\",\"ReferenceId\":\"r\"}";

    [Test]
    public void BuildOrders_SerializesExactlyTheAlbionDataClientFields()
    {
        var orders = AodpPayloadBuilder.BuildOrders([OrderJson], "3005");

        var json = AodpPayloadBuilder.Serialize(new AodpMarketUpload { Orders = orders });

        Assert.That(json, Is.EqualTo(
            "{\"Orders\":[{\"Id\":1,\"ItemTypeId\":\"T4_BAG\",\"ItemGroupTypeId\":\"T4_BAG\",\"LocationId\":\"3005\"," +
            "\"QualityLevel\":1,\"EnchantmentLevel\":0,\"UnitPriceSilver\":10000,\"Amount\":2,\"AuctionType\":\"offer\"," +
            "\"Expires\":\"2026-12-30T00:00:00\"}]}"));
    }

    [Test]
    public void BuildOrders_KeepsLocationIdFromOrderJson()
    {
        var raw = "{\"Id\":1,\"LocationId\":\"0007@BLACKBANK-2311\",\"ItemTypeId\":\"T4_BAG\"}";

        var orders = AodpPayloadBuilder.BuildOrders([raw], "3005");

        Assert.That(orders[0].LocationId, Is.EqualTo("0007@BLACKBANK-2311"));
    }

    [TestCase("{\"Id\":1,\"LocationId\":null}")]
    [TestCase("{\"Id\":1}")]
    [TestCase("{\"Id\":1,\"LocationId\":3005}")]
    [TestCase("{\"Id\":1,\"LocationId\":\"\"}")]
    public void BuildOrders_FallsBackToStateLocation(string raw)
    {
        var orders = AodpPayloadBuilder.BuildOrders([raw], "3005");

        Assert.That(orders[0].LocationId, Is.EqualTo("3005"));
    }

    [Test]
    public void BuildOrders_MatchesFieldNamesCaseInsensitively()
    {
        var orders = AodpPayloadBuilder.BuildOrders(["{\"itemtypeid\":\"T5_BAG\",\"unitpricesilver\":5}"], "3005");

        Assert.That(orders[0].ItemTypeId, Is.EqualTo("T5_BAG"));
        Assert.That(orders[0].UnitPriceSilver, Is.EqualTo(5));
    }

    [Test]
    public void BuildOrders_SkipsMalformedEntries()
    {
        var orders = AodpPayloadBuilder.BuildOrders(["not json", null, OrderJson], "3005");

        Assert.That(orders, Has.Count.EqualTo(1));
        Assert.That(orders[0].ItemTypeId, Is.EqualTo("T4_BAG"));
    }

    [Test]
    public void BuildOrders_IgnoresFieldsWithWrongType()
    {
        var orders = AodpPayloadBuilder.BuildOrders(["{\"Id\":\"abc\",\"Amount\":3,\"ItemTypeId\":7}"], "3005");

        Assert.That(orders[0].Id, Is.EqualTo(0));
        Assert.That(orders[0].Amount, Is.EqualTo(3));
        Assert.That(orders[0].ItemTypeId, Is.Null);
    }

    [Test]
    public void BuildHistories_KeepsUnsignedByteAmounts()
    {
        var histories = AodpPayloadBuilder.BuildHistories(new byte[] { 5, 200, 129 }, new long[] { 10, 20, 30 }, new long[] { 1, 2, 3 });

        Assert.That(histories.Select(x => x.ItemAmount), Is.EqualTo(new long[] { 129, 200, 5 }));
    }

    [Test]
    public void BuildHistories_InterpretsSmallNegativeAmountsAsUnsigned()
    {
        var histories = AodpPayloadBuilder.BuildHistories(new long[] { -3, -124 }, new long[] { 10, 20 }, new long[] { 2, 1 });

        Assert.That(histories.Select(x => x.ItemAmount), Is.EqualTo(new long[] { 253, 132 }));
    }

    [Test]
    public void BuildHistories_DropsAmountsBelowMinus124()
    {
        var histories = AodpPayloadBuilder.BuildHistories(new short[] { -125, 4 }, new long[] { 10, 20 }, new long[] { 1, 2 });

        Assert.That(histories, Has.Count.EqualTo(1));
        Assert.That(histories[0].ItemAmount, Is.EqualTo(4));
    }

    [Test]
    public void BuildHistories_UsesShortestArrayLength()
    {
        var histories = AodpPayloadBuilder.BuildHistories(new long[] { 1, 2, 3 }, new long[] { 10, 20 }, new long[] { 100, 200 });

        Assert.That(histories, Has.Count.EqualTo(2));
    }

    [Test]
    public void BuildHistories_SortsByTimestampDescendingAndKeepsRawValues()
    {
        var histories = AodpPayloadBuilder.BuildHistories(new int[] { 1, 2 }, new long[] { 50000, 70000 }, new long[] { 638000000000000000, 639000000000000000 });

        Assert.That(histories[0].Timestamp, Is.EqualTo(639000000000000000UL));
        Assert.That(histories[0].SilverAmount, Is.EqualTo(70000UL));
        Assert.That(histories[1].Timestamp, Is.EqualTo(638000000000000000UL));
    }

    [Test]
    public void BuildHistories_ReturnsEmptyForMissingArrays()
    {
        Assert.That(AodpPayloadBuilder.BuildHistories(null, null, null), Is.Empty);
    }

    [TestCase(-121, 135)]
    [TestCase(-1, 255)]
    [TestCase(500, 500)]
    [TestCase(-200, -200)]
    public void NormalizeItemIndex_AppliesAlbionDataClientCorrection(int input, int expected)
    {
        Assert.That(AodpPayloadBuilder.NormalizeItemIndex(input), Is.EqualTo(expected));
    }

    [Test]
    public void BuildGold_KeepsPricesAndTimestamps()
    {
        var gold = AodpPayloadBuilder.BuildGold(new int[] { 5000, 5100 }, new long[] { 1, 2 });

        Assert.That(AodpPayloadBuilder.Serialize(gold), Is.EqualTo("{\"Prices\":[5000,5100],\"Timestamps\":[1,2]}"));
    }

    [Test]
    public void SerializeHistories_UsesAlbionDataClientFieldNames()
    {
        var upload = new AodpMarketHistoriesUpload
        {
            AlbionId = 135,
            LocationId = "3005",
            QualityLevel = 1,
            Timescale = 0,
            MarketHistories = [new AodpMarketHistory { ItemAmount = 2, SilverAmount = 30000, Timestamp = 9 }]
        };

        Assert.That(AodpPayloadBuilder.Serialize(upload), Is.EqualTo(
            "{\"AlbionId\":135,\"LocationId\":\"3005\",\"QualityLevel\":1,\"Timescale\":0," +
            "\"MarketHistories\":[{\"ItemAmount\":2,\"SilverAmount\":30000,\"Timestamp\":9}]}"));
    }
}
