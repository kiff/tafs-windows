using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Protect;

namespace Tafs.App;

/// <summary>
/// A held step's ask over the window (the protect-the-job design's J3, J4 and J5), drawn from what tafs cloud serves
/// (<see cref="ServedAsk"/>). Until a run's held step is served to this app, it's drawn for screenshots alone: <c>--page
/// protect-ask</c> (J3, reading), <c>protect-send</c> (J4, a send off the job's sites) and <c>protect-stopped</c> (J5, a
/// step it didn't do and a run stopped with nobody there), each with <c>--sample</c>. The samples are example data.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The screenshot pages that draw an ask.</summary>
    static readonly string[] ProtectPages = ["protect-ask", "protect-send", "protect-stopped"];

    /// <summary>J3: a page on the job's site but off the request's path, so it asks.</summary>
    const string SampleRead = """
        {"kind":"ask","category":"read","site":"shop.example",
         "answers":[{"id":"just_this","signed":true},{"id":"for_this_job","signed":true},{"id":"always","signed":true},{"id":"not_this","signed":false}]}
        """;

    /// <summary>J4: a contact form whose request goes to a host the job never named, with a long message.</summary>
    const string SampleSend = """
        {"kind":"ask","category":"data_leaving","site":"supplies.example",
         "fields":[{"name":"Name","value":"Alex Martin"},{"name":"Company","value":"Atelier Nord"},
                   {"name":"Message","value":"Hello, could you send us a quote for 200 A4 binders? Thank you."}],
         "recipient":{"host":"forms.mail.example","path":"/supplies/quote"},
         "answers":[{"id":"just_this","signed":true},{"id":"for_this_job","signed":true},{"id":"not_this","signed":false}]}
        """;

    /// <summary>J5: a step outside the job, then a scheduled run's uncertain step with nobody there.</summary>
    const string SampleRefused = """{"kind":"refused_outside_job","category":"send","site":"shop.example","answers":[]}""";
    const string SampleNobody = """{"kind":"nobody_there","category":"change","site":"shop.example","answers":[]}""";

    /// <summary>Draws the sample asks for <paramref name="page"/> over the window, for a screenshot.</summary>
    void ShowProtectSample(string page)
    {
        var w = App.Words;
        var sheets = (page switch
        {
            "protect-send" => [SampleSend],
            "protect-stopped" => new[] { SampleRefused, SampleNobody },
            _ => [SampleRead],
        }).Select(json => AskSheet.Of(w, ServedAsk.Of(JsonDocument.Parse(json).RootElement))).OfType<AskSheet>();
        var column = new StackPanel { Spacing = 12, Padding = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var sheet in sheets) column.Children.Add(new AskSheetView(sheet, ChatViews.Themed));
        Root.Children.Add(new Grid
        {
            Background = ChatViews.Themed("TafsBackground"),
            Children = { new ScrollViewer { Content = column } },
        });
    }
}
