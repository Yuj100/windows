using Servera.Core.Frame;
using Servera.Core.Map;

namespace Servera.Core.Tests;

/// <summary>Coming closer: which page is on its way, there, or going back, whatever is pressed meanwhile.</summary>
public class CrossingsTests
{
    private static readonly Guid Shop = Guid.NewGuid(), Docs = Guid.NewGuid();
    private static readonly MapBox ShopCard = new(40, 100, 340, 200), DocsCard = new(400, 100, 340, 200);
    private readonly Crossings _crossings = new();

    private static MapBox? Card(Guid id) => id == Shop ? ShopCard : DocsCard;
    private static MapBox? Nowhere(Guid id) => null;

    private Crossing Opened(Guid id)
    {
        var crossing = _crossings.Come(id, Card);
        Assert.True(_crossings.End(crossing, crossing.Way));
        return crossing;
    }

    [Fact]
    public void ACardGrowsIntoItsPageAndBack()
    {
        var shop = _crossings.Come(Shop, Card);
        Assert.Equal((ShopCard, true, false), (shop.Card, shop.Opens, shop.Landed));
        Assert.Equal([Shop], _crossings.Away);
        Assert.False(_crossings.Covered);

        Assert.True(_crossings.End(shop, shop.Way));
        Assert.True(_crossings.Covered);

        Assert.Same(shop, _crossings.Leave(Card));
        Assert.False(_crossings.Covered);
        Assert.Null(_crossings.Open);
        Assert.Equal([Shop], _crossings.Away);

        Assert.True(_crossings.End(shop, shop.Way));
        Assert.Empty(_crossings.All);
        Assert.Empty(_crossings.Away);
    }

    /// <summary>It goes on from where it is, and the end of the way it did not finish says nothing.</summary>
    [Fact]
    public void ItCanBeTurnedAroundAtAnyMoment()
    {
        var shop = _crossings.Come(Shop, Card);
        var there = shop.Way;
        _crossings.Leave(Card);
        var back = shop.Way;
        Assert.False(_crossings.End(shop, there));
        Assert.Same(shop, _crossings.Come(Shop, Card));
        Assert.Equal(3, new[] { there, back, shop.Way }.Distinct().Count());
        Assert.False(_crossings.End(shop, back));
        Assert.Single(_crossings.All);
        Assert.True(_crossings.End(shop, shop.Way));
        Assert.True(_crossings.Covered);
    }

    [Fact]
    public void AnotherCardCanBePressedWhileOneIsOnItsWayBack()
    {
        var shop = Opened(Shop);
        _crossings.Leave(Card);
        var docs = _crossings.Come(Docs, Card);
        Assert.Equal([shop, docs], _crossings.All);
        Assert.Equal([Shop, Docs], _crossings.Away);
        Assert.Same(docs, _crossings.Open);
        // The first one lands in its card, and the second goes on.
        Assert.True(_crossings.End(shop, shop.Way));
        Assert.Equal([docs], _crossings.All);
        Assert.True(_crossings.End(docs, docs.Way));
        Assert.True(_crossings.Covered);
    }

    [Fact]
    public void WhatWasStillOnItsWayBackIsBehindThePageThatLands()
    {
        var shop = Opened(Shop);
        _crossings.Leave(Card);
        var docs = _crossings.Come(Docs, Card);
        Assert.True(_crossings.End(docs, docs.Way));
        Assert.Equal([docs], _crossings.All);
        Assert.False(_crossings.End(shop, shop.Way));
        Assert.True(_crossings.Covered);
    }

    /// <summary>Only the page changes, and the way back leads into the card of what is open now.</summary>
    [Fact]
    public void ANeighbourTakesThePlace()
    {
        var page = Opened(Shop);
        var way = page.Way;
        Assert.Same(page, _crossings.Come(Docs, Card));
        Assert.Equal((Docs, Shop, way, true), (page.Shows, page.From, page.Way, page.Landed));
        _crossings.Leave(Card);
        Assert.Equal((Docs, DocsCard), (page.From, page.Card));
        Assert.Equal([Docs], _crossings.Away);
    }

    [Fact]
    public void ANeighbourOnTheWayDoesNotStopIt()
    {
        var page = _crossings.Come(Shop, Card);
        var way = page.Way;
        _crossings.Come(Docs, Card);
        // It is still the first one's card that is out.
        Assert.Equal([Shop], _crossings.Away);
        Assert.True(_crossings.End(page, way));
    }

    [Fact]
    public void WithoutItsCardInSightAPageFades()
    {
        var page = _crossings.Come(Shop, Nowhere);
        Assert.Null(page.Card);
        Assert.Empty(_crossings.Away);
        _crossings.End(page, page.Way);
        // Its card is in sight now.
        _crossings.Leave(Card);
        Assert.Equal(ShopCard, page.Card);
    }

    [Fact]
    public void AWindowOpensOnItsPage()
    {
        var page = _crossings.Start(Shop);
        Assert.True(_crossings.Covered);
        Assert.Empty(_crossings.Away);
        Assert.Same(page, _crossings.Leave(Card));
        Assert.Equal([Shop], _crossings.Away);
    }

    [Fact]
    public void WithNothingOpenNothingGoesBack()
    {
        Assert.Null(_crossings.Leave(Card));
        Opened(Shop);
        _crossings.Leave(Card);
        Assert.Null(_crossings.Leave(Card));
    }

    [Fact]
    public void ACardIsInSightWhenAnyOfItIs()
    {
        Assert.True(Crossings.InSight(ShopCard, 1200, 700));
        Assert.True(Crossings.InSight(ShopCard with { Y = -199 }, 1200, 700));
        Assert.False(Crossings.InSight(ShopCard with { Y = -200 }, 1200, 700));
        Assert.False(Crossings.InSight(ShopCard with { Y = 700 }, 1200, 700));
        Assert.False(Crossings.InSight(ShopCard with { Width = 0 }, 1200, 700));
    }

    [Fact]
    public void TheCardStaysWhereItIsWhileTheRestComesNearer()
    {
        var push = Push.About(ShopCard);
        Assert.True(push.Scale > 1);
        Assert.Equal(ShopCard.MidX, ShopCard.MidX * push.Scale + push.X, 9);
        Assert.Equal(ShopCard.MidY, ShopCard.MidY * push.Scale + push.Y, 9);
        Assert.True(DocsCard.MidX * push.Scale + push.X > DocsCard.MidX);
    }
}
