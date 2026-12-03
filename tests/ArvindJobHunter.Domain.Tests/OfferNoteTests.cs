using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

/// <summary>The notes of an offer are what the user enters: tidied, checked against a few rules, and nothing more.</summary>
public sealed class OfferNoteTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);

    private static OfferNote Note(decimal? basePay = null, string? currency = null, string? payPeriod = null, string? bonus = null, string? workMode = null,
        string? notes = null, DateOnly? respondBy = null) =>
        OfferNote.Entered(Guid.NewGuid(), Guid.NewGuid(), basePay, currency, payPeriod, bonus, null, null, workMode, null, respondBy, null, notes, Now);

    [Fact]
    public void WhatIsEntered_IsTidied_AndNothingIsAdded()
    {
        var note = Note(85000.50m, " eur ", "year", "  10% of base, paid yearly  ", "hybrid", "   ");

        Assert.Equal((85000.50m, "EUR", "YEAR", "10% of base, paid yearly", "HYBRID", (string?)null),
            (note.BasePay, note.Currency, note.PayPeriod, note.Bonus, note.WorkMode, note.Notes));
        Assert.Empty(note.Problems());
        Assert.Equal(["base pay", "currency", "pay period", "bonus", "work mode"], note.FieldsEntered());
    }

    [Theory]
    [InlineData("EURO")]
    [InlineData("€")]
    [InlineData("E1R")]
    public void ACurrency_IsACodeOfThreeLetters(string currency)
    {
        Assert.Equal(["The currency is a code of three letters, such as EUR, GBP or USD."], Note(50000, currency, "YEAR").Problems()["currency"]);
    }

    [Fact]
    public void ABasePay_IsNotBelowZero_AndNamesItsCurrencyAndPeriod()
    {
        var problems = Note(-1).Problems();

        Assert.Equal(["The base pay cannot be below zero."], problems["basePay"]);
        Assert.Equal(["Name the currency of the base pay, such as EUR, GBP or USD."], problems["currency"]);
        Assert.Equal(["Say what period the base pay is for: a year, a month, a day or an hour."], problems["payPeriod"]);
        Assert.Empty(Note(0, "GBP", "MONTH").Problems());
    }

    [Fact]
    public void APeriodOrAWorkModeOutsideTheLists_AndATextOverTheLimit_AreRefused()
    {
        var problems = Note(payPeriod: "WEEK", workMode: "OFFICE", bonus: new string('x', OfferNote.MaxTextLength + 1)).Problems();

        Assert.Equal(["The pay period is one of YEAR, MONTH, DAY, HOUR."], problems["payPeriod"]);
        Assert.Equal(["The work mode is one of REMOTE, HYBRID, ONSITE."], problems["workMode"]);
        Assert.Equal([$"Keep this to {OfferNote.MaxTextLength:N0} characters; it has {OfferNote.MaxTextLength + 1:N0}."], problems["bonus"]);
        Assert.Empty(Note(bonus: new string('x', OfferNote.MaxTextLength)).Problems());
    }

    [Fact]
    public void ANoteWithNothingInIt_IsRefused_AndADateAloneIsANote()
    {
        Assert.Equal(["Enter at least one detail of the offer."], Note(notes: " ").Problems()[""]);
        Assert.Empty(Note(respondBy: new DateOnly(2026, 12, 7)).Problems());
    }
}
