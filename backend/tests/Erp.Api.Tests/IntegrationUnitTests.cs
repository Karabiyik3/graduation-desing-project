using Xunit;
using Erp.Api.Modules;

namespace Erp.Api.Tests;

public sealed class IntegrationUnitTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Calendar_event_is_valid_ics_in_utc_with_escaped_text()
    {
        var ics = CalendarFile.Event(Guid.Empty, "Interview: C#, .NET; backend", "Line one\nLine two", new(2026, 12, 3, 9, 30, 0, TimeSpan.FromHours(3)), new(2026, 12, 3, 10, 30, 0, TimeSpan.FromHours(3)), "Room 2", null, Stamp);
        Assert.StartsWith("BEGIN:VCALENDAR\r\nVERSION:2.0", ics);
        Assert.Contains("DTSTART:20261203T063000Z\r\n", ics);
        Assert.Contains("SUMMARY:Interview: C#\\, .NET\\; backend", ics);
        Assert.EndsWith("END:VEVENT\r\nEND:VCALENDAR\r\n", ics);
    }

    [Fact]
    public void All_day_leave_ends_on_the_day_after_the_last_day()
    {
        var ics = CalendarFile.AllDay(Guid.Empty, "Annual leave", "Approved", new(2026, 12, 7), new(2026, 12, 9), Stamp);
        Assert.Contains("DTSTART;VALUE=DATE:20261207", ics);
        Assert.Contains("DTEND;VALUE=DATE:20261210", ics);
    }

    [Fact]
    public void Central_bank_rates_parse_selected_currencies_per_unit()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <Tarih_Date Tarih="27.11.2026" Date="11/27/2026" Bulten_No="2026/225">
              <Currency CrossOrder="0" Kod="USD" CurrencyCode="USD"><Unit>1</Unit><CurrencyName>US DOLLAR</CurrencyName><ForexBuying>34.6120</ForexBuying><ForexSelling>34.6744</ForexSelling></Currency>
              <Currency CrossOrder="9" Kod="JPY" CurrencyCode="JPY"><Unit>100</Unit><CurrencyName>JAPENESE YEN</CurrencyName><ForexBuying>22.7000</ForexBuying><ForexSelling>22.8500</ForexSelling></Currency>
              <Currency CrossOrder="1" Kod="AUD" CurrencyCode="AUD"><Unit>1</Unit><CurrencyName>AUSTRALIAN DOLLAR</CurrencyName><ForexBuying>22.4</ForexBuying><ForexSelling>22.5</ForexSelling></Currency>
            </Tarih_Date>
            """;
        var rates = ExchangeRateService.Parse(xml);
        Assert.Equal(new DateOnly(2026, 11, 27), rates.Date);
        Assert.Equal(["USD", "JPY"], rates.Rates.Select(r => r.Code));
        Assert.Equal(34.6744m, rates.Rates[0].Selling);
        Assert.Equal(0.2285m, rates.Rates[1].Selling);
    }
}
