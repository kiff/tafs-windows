# Word book files ahead of the pin

The English of app 1.2's batch for Choose a plan and Get tafs ready, `app/strings/en/plans.json` and
`app/strings/en/ready.json` as kiff/tafs#2645 has them at 7214021, copied here byte for byte before the batch is merged
there, so `NewLinesTests` holds each English kept in `NewLines` to the batch's.

Once the pin reaches them, the word book's own lines are read in every language and this folder goes, with `NewLines`.
Never edit them here: a change is made in the shared repository and copied again.
