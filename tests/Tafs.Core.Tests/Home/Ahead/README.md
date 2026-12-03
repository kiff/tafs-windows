# Contract files ahead of the pin

tafs cloud's `GET /v1/ready` as the shared repository's `contracts/` has it in kiff/tafs#2644 at ed33488, copied here byte for
byte before those files are merged there, so Get tafs ready is tested against them now:

- `tafs-ready.json`: a new account with nothing done;
- `tafs-ready-some.json`: three of five done, one step unknown.

Once they're merged there and the pin reaches them, the tests read them from `shared/contracts/` (`SharedFiles.Contract`) and
this folder goes. Never edit them here: a change is made in the shared repository and copied again.
