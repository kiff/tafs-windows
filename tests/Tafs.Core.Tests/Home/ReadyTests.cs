using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Contracts;
using Tafs.Core.Home;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Home;

/// <summary>
/// Get tafs ready at the top of Home, from tafs cloud's <c>GET /v1/ready</c> as its contract files have it at the pin
/// (<c>shared/contracts/tafs-ready*.json</c>): the count over the five steps that aren't optional, unknown drawn as to do, the optional ones
/// apart, a step id the app doesn't know skipped, and gone once every step is done, when hidden, or when the read fails.
/// </summary>
[Part("home")]
public class ReadyTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static ReadyList File(string name) => ReadyList.Of(CloudRead.Of(ContractFile.Answer(SharedFiles.Contract(name))))!;

    static ReadyList? Answer(string json) => ReadyList.Of(CloudRead.Of(JsonDocument.Parse(json).RootElement));

    [Fact]
    public void A_new_account_has_five_left()
    {
        Assert.Equal("/v1/ready", ReadyList.Path);
        var ready = File("tafs-ready.json");
        Assert.Equal(["plan", "alerts", "app", "job", "card"], ready.Counted.Select(s => s.Id));
        Assert.Equal(["chrome", "computer", "watch"], ready.Optionals.Select(s => s.Id));
        Assert.Equal(5, ready.Left);
        Assert.Equal(ContractFile.Answer(SharedFiles.Contract("tafs-ready.json")).GetProperty("left").GetInt32(), ready.Left);
        Assert.Equal("0 of 5 done", ready.Progress(En));
        Assert.Equal(0, ready.Fraction);
        Assert.True(ready.Shows(hidden: false));
        Assert.False(ready.Shows(hidden: true));
    }

    [Fact]
    public void Some_done_has_two_left_and_unknown_is_drawn_as_to_do()
    {
        var ready = File("tafs-ready-some.json");
        Assert.Equal(2, ready.Left);
        Assert.Equal(ContractFile.Answer(SharedFiles.Contract("tafs-ready-some.json")).GetProperty("left").GetInt32(), ready.Left);
        Assert.Equal("3 of 5 done", ready.Progress(En));
        Assert.Equal(0.6, ready.Fraction, 3);
        // app's state is unknown: not done, with its button, as a step to do.
        var app = ReadyList.Line(En, ready.Steps.Single(s => s.Id == "app"));
        Assert.False(app.Step.Done);
        Assert.Equal("Connect your first app", app.Title);
        Assert.Equal("Your helpdesk, shop, mail or CRM: where the work is.", app.Why);
        Assert.Equal("Connect", app.Button);
        Assert.Equal(ReadyGoes.ConnectApps, app.Goes);
        // A done step keeps its title and has no button.
        var plan = ReadyList.Line(En, ready.Steps.Single(s => s.Id == "plan"));
        Assert.True(plan.Step.Done);
        Assert.Null(plan.Button);
        // Optional ones are apart: Chrome done, the computer to add, the watch with nothing to press here.
        Assert.Equal([true, false, false], ready.Optionals.Select(s => s.Done));
        Assert.Equal("Open", ReadyList.Line(En, ready.Optionals[1]).Button);
        Assert.Null(ReadyList.Line(En, ready.Optionals[2]).Button);
        Assert.Null(ReadyList.Line(En, ready.Optionals[1]).Why);
    }

    [Fact]
    public void Each_step_says_why_and_goes_where_it_s_done_on_this_computer()
    {
        var steps = File("tafs-ready.json").Steps.Select(s => ReadyList.Line(En, s)).ToList();
        Assert.Equal(["Choose a plan", "Turn on alerts", "Connect your first app", "Tell Coach the first job", "Sign the first Card",
            "Pair a Chrome", "Add your computer", "Ask something from your watch"], steps.Select(s => s.Title));
        Assert.Equal(["Choose", null, "Connect", "Start", "Review", "Open", "Open", null], steps.Select(s => s.Button));
        Assert.Equal([ReadyGoes.Plans, ReadyGoes.AlertsOnPhone, ReadyGoes.ConnectApps, ReadyGoes.Coach, ReadyGoes.Card,
            ReadyGoes.Chrome, ReadyGoes.Pairing, ReadyGoes.None], steps.Select(s => s.Goes));
        // No push on a computer: alerts says where to turn them on, in its button's place.
        Assert.Equal("Turn alerts on in the tafs app on your phone.", steps[1].InPlace);
        Assert.Equal("So you know at once when a taf needs your yes.", steps[1].Why);
        Assert.Equal(["Credits for your tafs' AI each month.", "So you know at once when a taf needs your yes.",
            "Your helpdesk, shop, mail or CRM: where the work is.", "In your own words, or pick a ready-made one.",
            "What the taf does alone, asks first, and never does.", null, null, null], steps.Select(s => s.Why));
        // The titles and buttons the word book had already are its own, in every language.
        var de = WordBook.Load(SharedFiles.Strings, "de");
        var plan = ReadyList.Line(de, File("tafs-ready.json").Steps[0]);
        Assert.Equal(de.Get("usage.choose_plan"), plan.Title);
        Assert.Equal(de.Get("common.choose"), plan.Button);
    }

    [Fact]
    public void An_unknown_step_id_is_skipped_and_so_is_one_listed_twice()
    {
        var ready = Answer("""{"steps":[{"id":"plan","state":"done"},{"id":"teleport","state":"todo"},{"id":"plan","state":"todo"},{"id":"app","state":"todo"},{"id":7},{"state":"todo"}],"left":1}""")!;
        Assert.Equal(["plan", "app"], ready.Steps.Select(s => s.Id));
        Assert.Equal("1 of 2 done", ready.Progress(En));
        // A state the app doesn't know is not done.
        Assert.False(Answer("""{"steps":[{"id":"plan","state":"maybe"}]}""")!.Steps[0].Done);
    }

    [Fact]
    public void It_leaves_once_every_step_is_done_and_a_failed_read_hides_it()
    {
        var done = Answer("""{"steps":[{"id":"plan","state":"done"},{"id":"alerts","state":"done"},{"id":"app","state":"done"},{"id":"job","state":"done"},{"id":"card","state":"done"},{"id":"watch","state":"todo","optional":true}],"left":0}""")!;
        Assert.Equal(0, done.Left);
        Assert.False(done.Shows(hidden: false));
        Assert.False(Answer("""{"steps":[]}""")!.Shows(hidden: false));
        var answer = ContractFile.Answer(SharedFiles.Contract("tafs-ready.json"));
        Assert.Null(ReadyList.Of(null));
        Assert.Null(ReadyList.Of(CloudRead.Unreached(En)));
        Assert.Null(ReadyList.Of(new CloudRead(answer, Status: 500)));
        Assert.Null(ReadyList.Of(new CloudRead(null, Status: 200)));
        Assert.Null(Answer("""{"left":5}"""));
        Assert.Null(Answer("[]"));
    }

    /// <summary>
    /// The shared vector for reading Get tafs ready (<c>shared/vectors/ready-read.json</c>), every case: each starts from its
    /// contract's answer, sets then removes JSON pointers, and the list drawn is the case's steps (none where it says null), with its
    /// done, total, complete and shows. The app's known ids are the vector's.
    /// </summary>
    [Fact]
    public void Every_case_of_the_ready_vector_reads_as_it_says()
    {
        var vector = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(RepoFiles.Root, "shared", "vectors", "ready-read.json")))!;
        Assert.Equal(vector["known"]!.AsArray().Select(k => (string)k!), ReadyList.Known);
        var ran = 0;
        foreach (var c in vector["cases"]!.AsArray())
        {
            var name = (string)c!["name"]!;
            var answer = JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract(Path.GetFileName((string)c["contract"]!))).GetRawText())!;
            foreach (var (pointer, value) in c["set"]?.AsObject() ?? new JsonObject())
                Set(answer, pointer, value?.DeepClone());
            foreach (var pointer in c["remove"]?.AsArray() ?? [])
                Remove(answer, (string)pointer!);
            var ready = Answer(answer.ToJsonString());
            var expect = c["expect"]!;
            if (expect["steps"] is null)
                Assert.True(ready is null, name);
            else
            {
                Assert.True(ready is not null, name);
                var steps = expect["steps"]!.AsArray().Select(s => new ReadyStep((string)s!["id"]!, (bool)s["done"]!, (bool)s["optional"]!));
                Assert.True(steps.SequenceEqual(ready!.Steps), $"{name}: {string.Join(", ", ready.Steps)}");
            }
            Assert.True((int)expect["done"]! == (ready?.Done ?? 0), name);
            Assert.True((int)expect["total"]! == (ready?.Total ?? 0), name);
            Assert.True((bool)expect["complete"]! == (ready?.Complete ?? false), name);
            Assert.True((bool)expect["shows"]! == (ready?.Shows(hidden: false) ?? false), name);
            ran++;
        }
        // Eleven cases at the pin: a lost one fails here.
        Assert.True(ran >= 11, $"{ran} cases ran");
    }

    /// <summary>An RFC 6901 pointer's tokens.</summary>
    static string[] Tokens(string pointer) => pointer.Split('/').Skip(1).Select(t => t.Replace("~1", "/").Replace("~0", "~")).ToArray();

    static JsonNode Parent(JsonNode doc, string[] path)
    {
        var at = doc;
        foreach (var t in path[..^1])
            at = (at is JsonArray a ? a[int.Parse(t, System.Globalization.CultureInfo.InvariantCulture)] : at[t]) ?? throw new InvalidOperationException($"no /{string.Join('/', path)}");
        return at;
    }

    /// <summary>Sets a pointer; on a list, its length appends, as the reference walk does, and past it is an error.</summary>
    static void Set(JsonNode doc, string pointer, JsonNode? value)
    {
        var path = Tokens(pointer);
        var p = Parent(doc, path);
        if (p is JsonArray a)
        {
            var i = int.Parse(path[^1], System.Globalization.CultureInfo.InvariantCulture);
            if (i == a.Count) a.Add(value);
            else if (i < a.Count) a[i] = value;
            else throw new InvalidOperationException($"no {pointer}");
        }
        else p[path[^1]] = value;
    }

    static void Remove(JsonNode doc, string pointer)
    {
        var path = Tokens(pointer);
        var p = Parent(doc, path);
        if (p is JsonArray a) a.RemoveAt(int.Parse(path[^1], System.Globalization.CultureInfo.InvariantCulture));
        else Assert.True(p.AsObject().Remove(path[^1]), $"no {pointer}");
    }
}
