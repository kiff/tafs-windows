# Contract files ahead of the pin

KIFF's `GET /v1/offering` as the shared repository's `contracts/` has it in kiff/tafs#2643 at 7b6dcc3, copied here byte for
byte before those files are merged there, so Choose a plan is tested against them now:

- `kiff-offering-web.json`: an account on Solo that kiff.dev bills;
- `kiff-offering-web-billed-elsewhere.json`: an account whose plan a store bills;
- `kiff-offering-web-no-plan.json`: an account with no plan;
- `kiff-offering-none.json`: nothing on sale.

Once they're merged there and the pin reaches them, the tests read them from `shared/contracts/` (`SharedFiles.Contract`) and
this folder goes. Never edit them here: a change is made in the shared repository and copied again.
