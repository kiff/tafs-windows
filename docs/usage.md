# Plan & usage

Plan & usage is the iPad's `UsageView`: the balance, then the Credits panel. Every line is tafs cloud's `words`, as it
writes them; the app adds nothing but their order. The core is `Tafs.Core.Usage.UsageScreen`; `UsagePage` draws it.

- **Panels** are the iPad's: the panel colour, corners of 18, a line around, 16 in, 16 apart.
- **The balance** (`GET /v1/usage/balance`):
  - `words` in 17 semibold;
  - a bar 5 high at `meter_pct`, clamped to 0–100, only where something bounds it;
  - `detail` in the soft colour;
  - `warning` in the tone's colour.
  - **The tone** (`state`): `ok` is calm (a green bar), `warning` is amber, and `waiting` is red (no new run starts).
    The panel's line takes the tone at 50%, and an unknown state reads `ok`.
- **The Credits panel** (`GET /v1/usage/credits`, this period or the one before):
  - the eyebrow, then Last period / This period, then the period's `words`;
  - each taf that used credits, most first, in its own panel;
  - **Coach's paid use** past its fair use: counted, in its own panel;
  - **Not counted:** its `words`, then each reason from `not_counted.lines[].words`;
  - the `note`, last.
  - It's left out when the balance says `credits_panel: false` (no plan and no run lately). A tafs cloud from before
    the flag doesn't say, and the panel shows.
- **Reading:** lenient, as on the iPad.
  - A field it can't read is left out, never the read: a `meter_pct` that isn't a number, a blank `detail`, a `raise`
    that isn't an object.
  - A balance with no `words`, or credits with no total, reads as none.

**As the session** (`UsageCalls`, `KiffUsage`, `UsagePage.Requests.cs`): signed in, the page reads everything again each
time it opens, as the iPad's `.task`: tafs cloud's balance (`GET /v1/usage/balance`) and both periods' credits
(`GET /v1/usage/credits`, `?period=previous`), KIFF's usage (`GET /v1/me/usage`) and whether this person manages billing
(`billing.manage` on KIFF's `/v1/me`). In the iPad's order:
- **The balance,** then, where tafs cloud offers Raise and the person manages billing, **Raise the limit**: its sheet shows
  tafs cloud's offer ("Raise the limit to €300") and the limit it's raised from ("The spend limit is €200 now.",
  `usage.raise_limit.from`), the signed `from_cents` in tafs cloud's `currency` (ISO 4217, at that code's own decimals,
  in the app's language; `RaiseOffer`, `Currencies`). Then Windows Hello's passkey and the device key
  ([approvals](approvals.md), Raise the limit and Decline). Without the limit or a currency: "The limit can't be raised
  from here right now." A session that can't sign: "This device can't approve. Approve on another device signed in to
  your account." Raised or not, everything is read again: after KIFF's "the limit changed", the balance offers the
  raise from the limit it is now.
- **Who bills the plan,** in one line ("Billed by KIFF").
- **Where to buy,** for whoever manages billing, where tafs cloud's balance sells Solo or packs (`Balance.WhereToBuy`): a
  PC has no store, so, unless the plan is Team already, "Get Team on kiff.dev"; Solo and the packs are bought with Buy on
  kiff.dev under **Choose a plan**. Only when there is no Choose a plan (a member, or KIFF's offering has nothing to
  draw): "Buy Solo or credits in the tafs app on your phone."
- **A member** (no `billing.manage`): their request waiting ("You asked an admin to raise the spend limit. An admin
  answers.") with Withdraw; else the last answer, and Ask an admin where the plan lets them ask (a raise on Company, a
  pack on Solo while packs are on sale): which pack, why (optional), Ask. Primary when the balance is waiting.
- **Someone who manages billing:** members' open requests in the shared words with their reason; on a raise, **Raise the
  limit** (the balance's, which answers every open request for one), on a pack where packs sell, Choose a plan (its Buy on
  kiff.dev), or, when KIFF's offering has nothing to draw, "Buy Solo or credits in the tafs app on your phone.", else
  the can't-approve line; and **Decline** with an optional note, signed the same way as Raise: Windows Hello's passkey over that very request, then this session's TPM key (`KIFF-Device-Signature`).
- **Choose a plan** ("Change plan" when KIFF marks the account's plan; Plan & usage's one row reads the same) (`PlansPage`, the owner's single list, as on every app, `PlansView`): a button under who bills the plan, shown only
  for whoever manages billing (`billing.manage`; only they can change the plan, and kiff.dev's upgrade page checks it again), as on Linux,
  and when KIFF's offering has something to draw, opening the plans in one column. A member sees no Choose a plan and no
  Buy: `PlansView.Of(offering, managesBilling)` is nothing for them, and Choose a plan draws nothing if reached. It reads KIFF's `GET /v1/offering?channel=web`
  itself, with the session (and `Accept-Language`) that reads KIFF's usage, each time Plan & usage or Choose a plan opens
  (`Offering`). A read that wasn't reached, wasn't a 2xx or isn't a JSON object draws nothing and offers no Buy, is never
  said as an error, and is never made up from anything else (no store flag, no tafs cloud balance). It is read
  leniently: an item without an id of KIFF's shape (`^[a-z0-9_-]{1,40}$`), a `kind` of `plan` or `pack`, or a name is
  left out, and so is a field of the wrong kind; a field KIFF leaves out is drawn as nothing.
  - **Each plan's card,** full width, one under the other in KIFF's order: its name; `who`; `price.text` large, on one
    line, with KIFF's `words.per_month` after it ("a month, VAT included" or "a month", KIFF's call for the channel and
    the buyer's country, so the app holds no tax rule); when KIFF sent none, no price at all (never a price without its
    period, nor a VAT or "a month" of the app's own). Then the card's one button, or why not in its place (below), and then what the
    plan adds to the one before it (`PlansView.Adds`): "Everything in {plan}, plus:" and only the `included` lines the plan
    before lacks, in KIFF's order, when the plan builds on it (it has every line of the plan before but at most that plan's
    credits line, the one starting with KIFF's non-empty `line` for it), never a heading over no lines; the first plan, or one that doesn't build on the plan
    before, lists all it includes with no heading. No badge, bar, price per 1,000, featured outline or Compare.
  - **Buy** only on an item with `buy: true` and a `product`, never on the current plan (`Offering.Draw`). A plan also
    has none while another channel bills the account's plan (`billed_by` isn't kiff.dev's own, `stripe`, whether or not
    KIFF sent `words.billed_elsewhere`), and none when buying it would change a plan (it names a `change`, KIFF says who
    bills the account's plan, or a plan is current): kiff.dev's checkout starts a plan, it never changes one, so no second
    subscription starts beside the one held. This is the shared vector's rule for kiff.dev (`vectors/offering-buy.json`),
    walked case by case in the tests. A Buy is filled, full width and the same on every card that has one, reading the
    word book's `billing.tier_on_web`, "Get {plan} on kiff.dev", with the item's own name as KIFF sends it ("Get Solo Plus
    on kiff.dev"), named "Choose {plan} · {price} a month" for a screen reader. No "Cancel anytime" on a card: the
    renewal line under the cards says how, once. Nothing else draws or hides it.
  - **Why not, in the button's place** on every card with no Buy (`PlanCard.Why`), never a disabled button or a blank
    card, as kiff/tafs's `vectors/plan-cards.json` says, walked case by case in the tests: "Current plan" on the
    account's plan; KIFF's `scheduled_line` on a plan KIFF marks `scheduled`, the one the store already moves the
    account to at the renewal (a downgrade chosen in the period), before any other reason, since a Buy would ask for the
    same change twice (a mark with no line, or a pack's, changes nothing); KIFF's `words.billed_elsewhere` while another
    channel bills it; KIFF's `words.cancel_first` when the
    account holds a plan kiff.dev's checkout can't change (whatever the plan's `buy` says); else the app's own line, "Not
    available here right now." (`plans.not_available`), also where KIFF sent no line for why. No price is drawn without
    its period: with no `words.per_month`, no plan shows a price or a Buy.
  - **Once under the cards:** KIFF's `words.renews`, then the Terms and Privacy links.
  - **The packs** after them, under `words.packs_title` and `words.packs_sub`, each with its price and its Buy where `buy`
    is true and it has a `product`, reading "Get {plan} on kiff.dev" with the pack's name ("Get 500 credits on
    kiff.dev").
  - **Nothing on sale:** KIFF's `words.none`, alone.
  - **A Buy opens kiff.dev's upgrade page** (`https://app.kiff.dev/upgrade`), the one place tafs is bought on the web; the
    page starts Stripe's checkout itself, so the app has no checkout of its own (`UpgradeLink`). It sends
    `POST /v1/me/upgrade-link` as the session (and `Accept-Language`) that reads KIFF's usage, with `{"plan": id}` or
    `{"pack": id}`, the item's id as KIFF gave it once its shape is checked, and nothing else (`BuyItem.For`). KIFF's
    answer is read leniently for its `url`, a short-lived one-time link that opens the page signed in to this account:
    `https://app.kiff.dev/upgrade#t=<token>`, the one-time token in the fragment, which the page swaps by a POST, so it
    never reaches a server log or a Referer (the contract will be `kiff-upgrade-link.json` in kiff/tafs).
    - **It opens in the browser only when it is the upgrade page:** https, exactly `app.kiff.dev`, the default port, no
      user part, the path exactly `/upgrade`, either no query or only the keys tafs cloud's `/upgrade` takes:
      `key=value` pairs joined by `&`, each key one of `plan`, `pack`, `lang`, `from` and each at most once, each value 1
      to 40 of `A`–`Z`, `a`–`z`, `0`–`9`, `_`, `-` (so `lang=pt-BR`), and from Windows `from` only `windows`; no empty
      `?`, key or value, no `%` escape, no `+`, no other character (so no invisible one such as U+200B or U+FEFF). The
      app's own plain page passes the same check. Then either no fragment or exactly one `#t=` followed by 16 to
      512 base64url characters (`A`–`Z`, `a`–`z`, `0`–`9`, `-`, `_`) and nothing else (no `&`, no other key, no second
      `#`, no `%` escape), and nothing a browser could read another way (a backslash, a space, a control character, a
      direction mark) (`UpgradeLink.Page`). It is opened exactly as given, never rebuilt or re-encoded, so the token
      stays in the fragment. Anything else opens nothing and reads "The request didn't go." with the app's own line
      (`billing.request.not_sent`, `error.ours`).
    - **Where KIFF has no link to give** (404, 405, 501) or isn't reached, the plain page opens, with a normal sign-in
      there: `https://app.kiff.dev/upgrade?plan=<id>` (or `?pack=<id>`), then `&lang=` the app's language when it is
      one of KIFF's tags (else none), then `&from=windows`, which only lets the page show Open tafs (the app's own
      link back, `tafs://upgrade/done`). Each part is escaped, and nothing else goes in it, never a fragment (`UpgradeLink.Plain`).
    - **Any other refusal** (`already_subscribed`, `billed_by_apple`, 401, 403, 409, 429, 5xx, …) opens nothing and says
      KIFF's `message`, in the app's language, as sent; with none, the app's line for its status (`error.signed_out`,
      `error.changed`, `error.down`, …), never KIFF's code.
    - A second press while one is out is ignored, and an answer that lands after a sign-out, or after Choose a plan was
      left, opens nothing.
    - **Open tafs on the page** opens `tafs://upgrade/done`, exactly: the `tafs` scheme, host `upgrade`, path `/done`, and
      no user, port, query or fragment (`UpgradeLink.IsBack`). It carries nothing: the window comes to the front and
      Choose a plan or Get tafs ready is read again, also when it was already in front, so the plan shown is what KIFF
      says, never what a link says was bought. A bare `tafs://`, or one with `?paid=`, is any other link: dropped, and
      the window isn't raised for it.
    - **Back at the front** (the window activated again), Choose a plan reads the offering again, and Home reads Get tafs
      ready again (`GET /v1/ready`), so the plan bought on the page shows as the account's.
  - **Its fixed labels** are the word book's `plans.*`, in every language ([words](words-and-contracts.md)); every other
    line is KIFF's. `who` and `badge` are drawn as sent; their keys (`who_key`, `badge_key`: `plans.who_*`,
    `plans.badge_*`) are ids for tests, and `country` is for display and isn't read.
- KIFF's read failing is said once, in red. A change goes one at a time, then everything is read again.
- `--page usage` or `usage-admin` with `--home` reads `usage-balance.json`, `usage-credits.json` and `kiff-usage.json`
  beside the Home file, and what kiff.dev sells, for Choose a plan, from `kiff-offering.json` there (none without it).

**Not on Windows in this release:** buying Solo and packs in an app store (a PC has none; what kiff.dev sells is bought
there, as above).

- **A taf's runs** (P10): a taf's row in Credits opens its Card › Usage in the period shown (`period=previous` for Last
  period), and a run that opens (`opens`) shows its own page: the request and what it did step by step.
- **A read that failed** keeps what was read before and says why in tafs cloud's words, in red: over the balance (alone when
  none was read), and under Credits' picker for the period shown. A tafs cloud without the read (404) says nothing.
