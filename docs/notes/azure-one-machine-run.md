---
id: note-azure-one-machine-run
title: "Design: the proof run on one plain machine"
type: decision-note
status: draft
owner: "@opus-coord-8w"
tags: [azure, cloud-burst, virtual-machine, teardown, cost-control, security]
links:
  - { to: architecture-azure-cloud-burst, rel: refines }
  - { to: spec-azure-cloud-burst, rel: relates-to }
review-by: "2027-06-29"
summary: >-
  New Batch accounts here may hold no pool, and plain machines have cores. So the same proof run solves on one virtual
  machine in the run's own group. Three ends leave it deallocated: its own clock, a small Logic App that exists
  before the machine, and the tool. The tool deletes nothing in Azure; a person removes the group, on written evidence. A paid trial without a solve proves the first two, each alone.
---

# Design: the proof run on one plain machine

**Order.** From the Coordinator, 2027-01-01, under Ruling 448; the shape of today is Ruling 459: in attended runs the tool deletes nothing. Built in `tools/azure/machine_run.py` (`--way machine`), `machine.py`, `observed.py` and three templates. One paid trial has met Azure (below).

**Labels.** **[S1]** to **[S18]**: read on 2027-01-01, under "Sources". **[T]**: only the paid trial shows it. **[assume]**: not read and not measured; what settles it stands beside it. Times: **t0** is the moment before the request that makes the machine, **W** the time limit of the solve, **E** the machine's end, fixed before t0.

## The answer in short

- Only a *deallocate* request to Azure's Resource Manager, or a deletion, stops the cost of the machine **[S1]**. A shutdown from inside leaves it *stopped*, and billed **[S2]**.
- Three ends deallocate: the machine's own clock, a Logic App, the tool. **While Azure's sign-in and its Resource Manager work, the machine is off at most 26 minutes after E when any one end fails, and at most 40 minutes after E when any two fail.** Both rest on an assumption: that Azure needs at most 10 minutes to deallocate. Nobody promises that.
- **The tool deletes nothing in Azure, on no path.** It ends with the result at home, the machine off, a list of all that stands, and `evidence.json`. A person removes the group with `watch_vm.py wipe`, a separate program that looks for itself.

## What was given up, and why

Eight reads found case after case in the code that decided whether the group may be deleted. With no deletion in the tool, no wrong answer of Azure can cost a result or a thing of somebody. So these are gone: the clearance, the proof that there is no result, the deletion of machine, endpoint and budget alert, `--even-unfetched`, `--delete-leftovers`, and the file's memory of an overrun. The price:

- The group stands after each run, at about $0.95 a day ($1.66 after a trial: two disks, two addresses), until a person acts. No new run starts before that.
- Nobody is warned by the tool when that is forgotten; the watch shows the group at each look.
- After a crash the evidence can lack a word, for instance that the machine was seen running. Then `wipe` refuses, and the group comes to the Owner the same day.
- A machine that is off and comes on again after the tool has ended is ended only by the Logic App, which asks every 5 minutes, and by the Coordinator at the watch; the first machine of a trial by the Coordinator alone, since the Logic App then names the second. Before, the group was gone by then. So the watch goes on until the group is gone.
- In the product a person cannot be asked to do this. Its design states its own model first.

## The threat model

From the Owner (Ruling 454, part D1), in the words of that seat. "The model binds the trial, the section, the wing and the campaign, all in his one subscription, and nothing else."

- **The deletion is the watch's** (Ruling 459). What follows holds for what the tool does: it ends machines and writes. A machine of somebody that carries our mark can be deallocated by it; this is set aside, since a start undoes it.
- **In scope:** "every answer of Azure that is wrong, late or missing, alone and in pairs; a crash, a lost connection, a laptop that sleeps; what Azure adds by itself; and the accident of a person: whatever stands in the group at the clearing look and is not shown to be of this run stops the deletion, and nothing that is not shown to be ours is ended, written or deleted singly."
- **Out of scope:** "a deliberate act inside our group by one who holds his sign-in, since that one can delete or start anything there without the tool."
- **Known rest:** the moment between the last look of `wipe` and the deletion, which Azure does without a condition.
- **It rests on one fact,** Reported: he alone has rights there. The Coordinator reads once, before the trial, who holds rights on the subscription. "A second person or an automation with rights ends the model."
- **Not the model of the product.** In a subscription of other people a colleague, a policy or an automation in our group is the normal case. The Burst of the product states its own before code.

## The parts, all in the group of the run

| Part | What it is | How it fails | Who notices |
|---|---|---|---|
| **Group** `cfdw-proof-<run>` | as today; new tag `way=machine` | nobody removes it | the watch; each later start names it, and refuses |
| **Two identities** | the machine's `cfdw-node`, and the Logic App's own | the right comes up to 10 minutes late **[S4]** | the tool reads both rights before t0; each end asks again |
| **Logic App** `cfdw-end` | from E + 10 on, every 5 minutes until the group is gone, one fixed request: deallocate this machine. Made **before** the machine | disabled, wrong time, no right | the tool reads state, time and right before t0; the trial |
| **Network** | one private subnet. In: nothing. Out: port 443 to the private endpoint and to `AzureResourceManager` **[S5]**, nothing else | a rule is wrong | rules both ways, their binding to the subnet and "default outbound off" are read before t0, the effective rules after; negative tests |
| **Private endpoint** `cfdw-blob` | as today, to this one storage account, at a fixed private address **[S14]** that `machine.py` writes into the machine's own host list. So no DNS zone | no fetch | no word `began`: the tool ends the machine 35 minutes after t0 |
| **Address** | one, Standard, on the one card, for the way out only. Closed inbound by itself **[S13]** and by our rules | a rule lets something in | as Network |
| **Storage** | as today: three containers, no keys, the 7-day rule | as today | as today |
| **Machine** `cfdw-vm-<n>` | one; a name is never used twice in a group. Disk, card and address are deleted with it **[S15]** | no capacity; start text fails; it hangs | the deployment; the missing word; the ends |
| **Start text** `machine.py` | runs as root | its error is none for Azure **[S6]** | the state words, in `out` under `words/` and never taken for a result |

Gone: NAT gateway, the Batch endpoint, both DNS zones, account and pool.

**The machine as it is made.** An Ubuntu 24.04 image of generation 2 by its exact version. Trusted Launch with Secure Boot and virtual TPM. No password; SSH masked, and the private half of its key is never kept. Extensions, boot diagnostics and serial login off. After it is made the tool reads back: one card, one Standard address, only `cfdw-node` attached, no extension, no rule or forwarding that was not asked for. Anything else ends it at once.

**Inside.** The first start puts two system services in place; they run at every start, before anything else, in this order. (1) The clock: a system timer with E as an absolute time. (2) The local firewall, since any code on the machine could ask for its token **[S7]**: the metadata service (169.254.169.254) and the platform address (168.63.129.16, also DNS) answer only root; the solver's user has the loopback and nothing else. The system's own DNS service is off; root asks the platform address itself. (3) A test as the solver's user, which must reach a port that root opens for it on the loopback, so that the question itself is known to work, and then none of the rest. If 2 or 3 fails, nothing is fetched and the machine deallocates itself. Only then bundle and case are fetched and run.

**In and out.** Before t0 the person puts the bundle into `image`; the tool reads every part back by its name and size, and the machine by its hash. Then the record is sealed (below), and the machine is made by one request with typed values: storage name and private address, job name, hash of the bundle, hash of `request.json`, E. The machine checks the manifest, then each file in it, and installs. **The case goes up only after the outside watch has named the machine**, as Ruling 448 asks; the machine waits for it, and ends itself when none came 20 minutes after t0. The case must fit the pinned hash of `request.json`, which holds the hashes of its files. The solve runs as a user without rights. When it is over, root kills all that this user left running, takes its files without following a link, and then uploads a fixed list of names, each a regular file, never a link, each under a size limit; `result.json` last.

**Rights.** The person: write `image` and `case`, read `out`. The machine: read `image` and `case`, write `out`. Machine and Logic App: the built-in role *Desktop Virtualization Power On Off Contributor* on the **group**, so that the right stands before t0 **[S8]**. It can deallocate, and it can neither make, change nor delete a machine. It can also *start* and *restart*, and names ten actions of Scheduled Actions, **`virtualMachinesSubmitStart`** and `ExecuteStart` among them, so a stolen token could turn the machine on again, also later. Against that: the Logic App repeats every 5 minutes, and the watch looks until the group is gone. A deployment cannot do more than its sender may (Security lens, Inferred).

**What is private** (Ruling 451). No account name, id, address or key stands in the repository, its records, briefs or commits, in a log, an audit entry, a message, or a typed command. A value that lives for one command on the laptop, outside every repository, is not meant. So the name of the subscription and the mail address come from two environment variables (`CFDW_AZURE_SUBSCRIPTION`, `CFDW_ALERT_ADDRESS`), never typed into a command, and the tool takes them out of its environment before it starts any program. The name is compared here and goes to no command. The address, the person's object id and all other values of a deployment go to the CLI in a file, in a folder that Windows opens to the person and the administrators alone; it is deleted when the command is over, and what a kill left is deleted by the next start. After a crash `clean` runs at once, and the folder is seen gone. When another program holds the file, its deletion is tried again; a folder that stays stops a new start, and `fetch` and `clean` go on with a warning. After the trial and before the join `tools/azure/scan_private.py` looks for the four values in worktree, run folder and logs, and prints only counts. The id of the subscription does stand on each command line. Azure itself keeps the address in the budget alert and the object id in three rights until the group is gone, and the caller's name and address in the Activity Log for 90 days; the tool says so before it asks for consent. In the history of deployments both are secure strings.

**Only ours is touched.** A machine is deallocated only when the last list and the last question by its name both show the mark of the run and the id that the first look wrote down (as a hash). Else nothing is asked of it, and the tool says that it may still bill. The one place where the tool calls Azure refuses every command that deletes.

**One subscription.** Only the one that the person names is read or touched (the human, 2027-01-01). Each command carries its id. The list of subscriptions is asked for once in each start, to find that id, and then that one row again by its id; of its other rows nothing is used, shown or kept. The tool never looks for its groups anywhere else, and never changes which subscription the CLI has chosen. One question, who is signed in, takes no subscription: Azure answers it for the chosen one. So the tool refuses to start when the row of the named subscription does not say that it is the chosen one.

## The guarantee, step by step

E is t0 + 15 minutes (start, installation, sight by the watch) + W.

| End | Asks first | Steps | Off by |
|---|---|---|---|
| **1. The clock inside**, also right after the upload | E, then each minute | 1 lost request + 10 to deallocate | E + 11 |
| **2. The Logic App** **[S9]** | E + 10, then every 5 | 1 late trigger + 5 for one lost request + 10 to deallocate | **E + 26** |
| **3. The tool**, as soon as the result is here | else E + 10 | it asks for the deallocation, again in each round until it is off: 20 for calls and repeats, 10 to deallocate | **E + 40** |

**[assume]**: 10 minutes for a deallocation. The trial measures it and writes it into its sealed note; the tool uses the longer of the two in its waits and in every sum below.

**What the guarantee does not hold.** Sign-in or Resource Manager down, a deallocation that takes longer than assumed, or all three ends broken: no bound. Then two notices come from outside:

- **The Coordinator's watch**, a look every minute at each machine and its state, until the group is gone. **It is a condition of every start, trial and solve:** the tool refuses without a sign of life of the watch younger than 10 minutes. Its deadline is **E + 30** (trial: t0 + 55); then it deallocates by hand. The tool writes that time on the screen and into the record.
- **The budget mail**, hours late.

**A lost laptop** leaves what a good run leaves: once the machine is off, the group stands at about $0.95 a day (disk $0.59, address $0.12, endpoint $0.24).

**One list of answers.** Every raw answer of Azure about the group goes into one list, at the one place where the tool calls Azure and before anything reads it. `observed.py`, a file without a call and without a clock, says what the list shows. It concludes something good only from answers that show it.

- **The machine is off**: two answers in a row about its *power* said `deallocated`, or that it is not found by its name while the list does not show it. A list, and an answer without a word for the power, prove nothing. Between two such moments more than 20 minutes apart nothing is proven. Any other state after it was off means that it came on again. Until it is proven off, its minutes count as billed; when they are more than was shown, the tool says `MORE THAN SHOWN`.
- **What stands in the group**: the last list, and for each thing the recorded request that made it. Right after each request, also one whose answer was lost, the tool reads the list of all things. What that request makes, by kind and name, hangs on what it must, and was made between the request and its answer (two minutes on each side, for two clocks), is written down with its id **and the time at which Azure made it**. Later a thing is ours only with that very id and time. Else it is listed as *not by a recorded request*.
- **A half passed**: see the trial.

**One deadline for each part.** Everything before the first machine ends after 60 minutes, the arming of the Logic App after 20, all from t0 to the last file of the case at t0 + 15, and the wait at E + 10. Each limits every call and every repeat in it, so no file that stalls keeps a machine on. What ends the machine has a time of its own and waits behind none of them. In a half of the trial the last wait with a machine that may be on ends at t0 + 50.

**The one rule on money,** tested over every world of the table: what the stand-in counts, which the tool never sees, stays within the minutes that were shown, or the tool says `MORE THAN SHOWN` or that a machine may be on. The longest order in a half: t0 + 50, two rounds of 17 minutes in all. So a half is off by **t0 + 67**.

**When compute goes on billing for good:** the clock inside fails, *and* the Logic App fails, *and* the tool cannot sign in or its computer is gone. Each one alone ends it. Then it costs $26.24 a day (F16as_v7), $43.78 (D32ads_v6) or about $3.29 (trial), and $0.95 beside it, until the watch or a person ends it: in the portal, from any computer or telephone, *Stop* the machine or delete its group.

## The result, and when it is deleted

- **Time to publish.** The solve stops at E - 15 at the latest: the product sets its deadline 15 minutes before its time limit, and the tool sends no case whose time limit ends after E. Checking and packing end at E - 8 at the latest, the upload at E - 1; each is stopped by its own time limit, and only then the machine asks for its deallocation. So the clock never cuts an upload that is still allowed to run. `result.json` names every file with its size and hash and goes up last. Without it, or with a file that does not fit it, what stands there is a partial upload: it is never taken for a result, and never deleted as if it were empty.
- **Seven days.** The storage deletes the files of a run 7 days after they were written. That is the limit of keeping: a result not brought by then is lost. Screen and record give the date.
- **No result is given up by the tool.** It brings the files, checks each against `result.json`, makes a second copy, and the product takes it. When two lists name no file of the run after the machine was off, or what came does not fit, the exit is 6 and everything stands as it is; `fetch` can look again.
- **That a case was sent** stands in the record and in the file that only grows, before the case is whole. An older `run.json` that is put back undoes nothing.

## The end of a run, and who removes the group

The tool names all that stands, with the request that made it, what it costs a day and the hour until which that is in the highest cost (1 hour after a trial, 3 after a solve; ours). Beside the result it writes **`evidence.json`**, with the three conditions of Ruling 459, each with the time and the answer it came from, and `not shown` where it was not seen:

1. the result is here, each file with its size and hash; or no case was sent, by the storage itself;
2. each thing by kind, name, time of creation and holder, with its recorded request;
3. each machine running (Azure and the watch), and then deallocated twice.

No id of the subscription or of a person is in it. It names our group and storage, so it stays in the folder of the run, outside every repository. **`watch_vm.py wipe <evidence.json>`** is the only deletion. Its text is `tools/azure/machine_watch.py`; the caller in the handoff folder gives it the name of the subscription, the log and the sign of life, which stay outside the repository. It needs the evidence with all three shown, **and** sees with its own calls: our subscription, our name and mark and the mark of the run; the files right on this disk; in the evidence each machine running and then twice off, or never made; each machine deallocated in two looks half a minute apart; the same things and nothing else. Then, as the last answers before the deletion, all things and the power of each machine once more, both within 60 seconds (ours), else it refuses. Anything else: it refuses, says why, and the group stands.

**The tool's own word proves nothing about the group.** A machine can come on after the tool's last look, and a list can leave out a thing of somebody: then exit 0 and `evidence.json` are better than the truth. So the tool looks at the power once more after its last list, and only the watch's own fresh looks count for the deletion. **The watch believes no single list that something is gone:** a group that it saw before is asked for by its name, and a machine that it saw before and that is not in the list counts as one that may bill. Before, two lists in a row that left out the group ended the watch with a group standing (found by the lies of 2027-01-02).

| Exit | Result at home? | Means |
|---|---|---|
| 0 | yes | inside the bands, machine off; or the trial passed; or `clean` found nothing that waits |
| 3 | yes | outside a band, or the run in Azure did not complete |
| 7 | yes | and a machine may still be on |
| 1 | no | no case was sent: stopped before, or a half failed |
| 6 | no | one stands in Azure, or can |
| 5 | no | and a machine may still be on, or a group is not known |
| 2, 4 | | refused; no room or no cores |

*Gone*: the machine is not found by its name **and** not in the list of the group. *Off*: `deallocated`, never `stopped`, in two reads.

## Record, recovery and exits, from the Batch way

- **A file that only grows,** `burst-facts.jsonl` beside the list of the runs, holds what nothing may take back, one sealed line for each: each request, before it goes out; what it made, and when; each machine and its end; that a case was sent. With a line that cannot be read a case counts as sent.
- **Sealed before t0:** group, mark, name of the machine, size, E, deadline of the watch, price and cap, and "creation asked". So a kill at any moment leaves a record of what may bill.
- **t0 is 4 minutes ahead of the setting of the Logic App.** When that is not read back by then, all its times are set anew, three times at most. Before the first t0 the tool waits until the rights are 10 minutes old **[S4]**.
- **A lost reply to the creation** is settled by the fixed name, a look a minute, until the machine must have its case (trial: until the tool steps in). Found: the run goes on, or the machine is ended. Not found: the group's deployment of that name is read too. While it runs, or cannot be read, the creation may still be under way: it is cancelled, and looked for again. There is no machine only when the deployment has ended, or is itself not found for 15 minutes **[assume]**, and the machine is found neither by its name nor in the list, twice. Until then the group is named, and the exit is 5. Nothing is ever asked for a second time under another name.
- **The same case.** The run of this computer, its id and the key of its case are fixed at the check. The product makes that very run ready, not the last one of then, and another key stops the run before a machine is made.
- **`fetch`, `clean` and each start** first look at every group of the list. If E is over, or cannot be read, the machine is deallocated at once, before anything is waited for or brought.
- **Every open group** is named with what it costs a day. A group that a person removed is settled at the next start; when nobody saw its machine go off, that is said once more.

## The trial, without a solve

Two halves, a new machine each, the real text, no case. In each half one end is tested at t0 + 12, and **the other one is set to t0 + 35 and not left out**. So when the tool is killed and the tested end fails, the other still ends the machine. **The stop for a machine that gets no case, at minute 20, is off in the trial**, and the tool says so on the screen and in the record: it would end the machine with the identity that half 1 looks for. Nothing but the two clocks asks for a deallocation from inside.

| | Half 1: the clock | Half 2: the Logic App |
|---|---|---|
| Asks at t0 + 12 | clock | Logic App |
| Must be off by | t0 + 28 | t0 + 28 |
| The tool steps in, and the half has failed | t0 + 30, off by t0 + 67 | the same |
| The other end asks | Logic App t0 + 35, off by t0 + 51 | clock t0 + 35, off by t0 + 46 |
| The watch ends it by hand | t0 + 55 | t0 + 55 |

A half passes only when **all** of this was seen, in this order: the machine *running*; then *deallocated* by t0 + 28, twice; and in the Activity Log one **succeeded** deallocation of this machine's name, by the object id of the expected identity, between the two sights. The machine's own id is there at both sights and is the same; with no id the half fails. A machine that was off and runs again, also that of the first half during the second, is asked to go off at once, and the trial has failed. **Any other hand in the log or in the tool's record (start, stop, deallocate, delete; the tool and the watch too, also after the machine was off) fails that half**, for good: a new trial is needed, out of the same $5. The machine then stays there, off, and its power is read at least every two minutes. The log comes 3 to 20 minutes late **[S16]**, so it is read only from 20 minutes after the machine was off, and then for 10 minutes at most. Three readings must each show the act of the tested end. After the act of the tested end nothing else may stand in any reading, **but for further requests of our two ends to deallocate**: the Logic App repeats every 5 minutes, so they stand there in each good half, and they start nothing. Before the note is sealed both machines are read once more: off, and never on again. No entry is a failure, not a pass. What fails is named: each rule, right or setting that differs, and an entry of the log without an identity by the names of its claims.

The sealed note of a passed trial holds family, size, region and the hashes of `machine.py` and the templates. A solve without a note that fits is refused. Not shown by the trial: that Azure has room for the large size.

**Negative tests, each must be refused, seen in the trial,** in an answer that holds exactly these six by their names. It counts only with the mark of the run and the name of the machine, which the machine reads from its metadata; the word `solved` carries both too: another storage account; an address in the internet; the token and the platform address as the solver's user; writing `image` and `case` as the machine. A refused writing counts only when the writing itself went out, with a token that was had before, and got its 403. A refused token, another number, no answer, and a question that timed out or did not start are told as *cannot be told*, and then the half does not pass.

## Highest cost

**A price is an answer only when every word of its line fits:** the size, and the SKU, the product and the meter of that very size (`F16as v7`, `Virtual Machines Fasv7 Series`); a blank word is none. The file of the day holds the line as it came, and the same function judges it each time. The real answers for all ten prices of this way, read on 2027-01-02 with the very questions of the tool, stand in `tests/fixtures/azure-prices-2027-01-02.json`; each gives one price, also for the D sizes, and the stand-in answers with them (Verified).

**Tiers are one price.** Where a price falls with the amount, the list gives a line for each tier: the transfer out has six, the first 100 GB free, then $0.087 down to $0.05. Lines that are the same in every word but the tier and its price count as one price, **the highest of all tiers**, whatever our amount is. Lines that differ in anything else, one tier twice, or the free tier alone give no price. The real start of 2027-01-02 was refused here, before anything was made: the free tier counted as a price that is none, and the stand-in had given one line for each part.

Read 2027-01-01, West US 3, an hour **[S10]**: F16as_v7 $1.093, D32ads_v6 $1.824, F2as_v7 $0.137, D2ads_v6 $0.114; disk, address and endpoint together $0.04, counted from the setup on. Storage and transfer: $0.26 a solve, from 2.5 GB in all (the result is 2 GB at most, Ruling 434), $0.087 a GB out as if the free 100 GB of the month were used up, $0.01 a GB through the endpoint, $0.0184 a GB and month; $0.05 a trial. The group counts as standing until the hour of the wipe. **These are the highest costs only as long as a deallocation takes at most 10 minutes**; a longer one that the trial measured goes into the sums. The tool reads the price of every one of these parts on the day, rounds only the sum, and up, and refuses a start above its cap, and one above a limit of its own kind (our own numbers: trial $0.75, section $3.47, wing $6.77 on F16as_v7; $0.68, $5.45, $10.88 on D32ads_v6); a price that is not found refuses it too. The price service answers a question now and then with HTTP 429 (Reported, 2027-01-01: about one in three, and it stopped the first three starts). A 429, a 5xx or a lost line is asked again after the time that the service names, else after 5, 15, 30 and then 60 seconds; all prices together have 5 minutes, and then the start is refused; an answer that comes later is not used. **Each price is read once a day** (the human, 2027-01-01): what was read well stands at once, also when the start is then refused, in `prices.json`, beside the list of the runs and outside every repository, with service, product, meter, size, region, unit, currency and the time of reading. A start takes what is younger than 24 hours, reads only what is missing, and says the time of the oldest one. A line that is damaged, or whose number is not finite and positive, is not used. **A price counts only when its line names what was asked:** service, region, size or product and meter, unit and currency are each compared, in the answer and in the file. The cap is a whole number of dollars, and the budget alert gets the same number.

| | Minutes at most | F16as_v7 | D32ads_v6 | Cap |
|---|---|---|---|---|
| Trial, 2-core size | 2 x 67 = 134; beside it 60 for the setup, 100 for arming and the log, 60 until the wipe | $0.68 | $0.63 | with the section $5 |
| Section | 15 + 60 + 40 = 115; beside it 80 for the setup, 180 until the wipe | $2.61 | $4.01 | with the trial $5 |
| Trial and section | | **$3.29** | **$4.64** | $5 |
| Wing | 15 + 200 + 40 = 255; beside it 80 and 180 | **$5.25** | **$8.36** | $10 |

The section gets only what the trials and sections before it left: what each was counted with at its end, or its highest cost. Each day that the group stands longer adds $0.95, $1.66 after a trial.

Before anything is made the tool also reads: cores granted for family and region, the size offered, the clock, and that `Microsoft.Compute` and `Microsoft.Logic` are registered. It never registers one: by Ruling 446 a further provider goes to the Owner first.

## What lies there, and for how long

- **Image and patches.** One exact image, no updates: the machine cannot reach them, and lives for hours.
- **Encryption.** Disk and storage are encrypted at rest with Azure's keys; caches and temporary disks are not **[S17]**. The local disk of D32ads_v6 is not used. Encryption at the host is not asked for: it is a switch of the subscription **[assume]**.
- **Token.** One taken from the machine is good for about 24 hours (Security lens), also after the machine is gone; its rights end with the group.
- **The design in Azure:** the case, its mesh and the result, in the storage (7 days or until the group goes) and on the disk (until the group goes).
- **What outlives the group:** the Activity Log, 90 days **[S16]**, with the caller's name and address.
- **Not recorded:** who read the storage. There is no access log.
- **On the screen and in our files:** never raw log JSON, names, ids or addresses.
- **What remains:** somebody who becomes root on the machine has its token and the platform's DNS as a way out, for the hours it lives.

## What was read and not taken

- **Auto-shutdown** (`Microsoft.DevTestLab/schedules`): none of its pages says that it deallocates **[S11]**; once a day only.
- **Scheduled Actions**: deallocates **[S12]**, but runs once and can be set only after the machine exists. The form that stands in the group is a preview.
- **No way out at all**: the Resource Manager is then out of reach, and with it end 1. Its own private endpoint goes only at the root of the tenant **[S3]**.
- **NAT gateway**: two parts for one; the Security lens accepts the address.
- **The storage of the region by its service tag**: it would let the machine reach any storage account.

## How it is tested

`tests/test_azure_machine_run.py` plays whole runs on a stand-in: each world (an end that fails, two, all three; *stopped* in place of *deallocated*; on again; lost replies; a log that is late, empty or has another hand in it; rules, cards and rights that differ; a machine of somebody; a silent watch; day 7), a kill at every write and the next start, each call with each wrong answer, and each field of what this computer wrote down, harmed. It is judged by the truth of the stand-in: the minutes billed, the result, what stands, and **that the evidence shows nothing better than the truth**. Any command that deletes is red. `tests/test_azure_machine_lies.py` puts wrong answers on top, alone and in pairs, for one answer or for 25 or 60 minutes. **Each world of the lies ends with the watch**, on the same stand-in and with the lies that still stand: it looks each minute, and somebody lets it wipe, at once and after twenty minutes. Red is: a deletion of a group with a thing of somebody in it, a machine that is on, or a result that is not at home; any deletion by the tool; a machine that is on while neither program says so at a look that got no wrong answer of its own; a watch that ends while the group stands. Where only the tool's word is better than the truth, the row is counted and printed, and is no break. `WatchPlants` shows that the judge sees a wipe that believes the evidence alone. The wipe has its own test, `tests/test_azure_machine_watch.py`.

**Exits that the new shape changed,** each judged: a deallocation that never comes ends with 7 (result here) or 5, since no deletion takes the machine along; a case without a result here ends with 6, since a list that names none proves nothing; a machine of somebody in the group changes no exit, and the wipe refuses; a laptop that slept past the end ends with 0 when the result is here and the machine off, and says `MORE THAN SHOWN`.

**Not on a stand-in and not on Windows:** the refusal of a link, the two services, the firewall at work and a real upload. `tools/azure/machine_trial.py` shows them on a hosted Ubuntu runner, with the addresses of Azure in a network of their own beside the runner (`.github/workflows/azure-machine-trial.yml`). Result: run 53203671986 of 96c35b7d7, 20 ok and 0 red (Reported by the Coordinator). `machine.py` changed after it, so it is run again at the head of the next trial. The first one, 53201468492, was red: its addresses were those of the runner itself, which are reached by the loopback, and the wall lets that pass.

**Still open:** the minutes of a deallocation and how the log names an identity **[T]**; whether the image starts on both families with Secure Boot **[S18] [T]**; whether 64 GB is enough for the wing: `Not recorded`; that a machine that is off shows no other state when the Logic App asks it again **[assume]**, which the next trial shows.

## Seen in Azure, 2027-01-01

The first paid trial (head cc98858e1, $0.07 at most, Reported by the Coordinator; the answers stand with planted ids in the handoff folder `az-proof/real-1`, outside the repository). Half 1 ended itself 1.6 minutes after t0, as it must when something differs.

- **All that `is_as_asked` reads was as asked for, but one thing:** the rules that hold at the card came in two parts, our four, and a second one that holds only `DefaultIPv6OutboundDeny`, which is Azure's own. They are now judged by what they mean: access, direction, protocol, prefixes and ports. One part holds all of ours; any open rule that is not ours fails, unless our rule that closes that direction stands before it, as with the ordinary rules of Azure at 65000 and later. Each other part holds closed rules alone. The rule that closes a direction covers every port, every protocol and every address; one for `::/0` says nothing of IPv4 and takes no place. Azure writes our `*` as `0.0.0.0/0` (Inferred), so the closing of IPv6 rests on a second fact: the card has IPv4 addresses alone, which is read beside the rules. Only the names were seen; the form of the fields is from the page of Microsoft (Inferred), so the next trial shows it **[T]**.
- **The card of the private endpoint hangs on the endpoint** (`managedBy`), and its name is `cfdw-blob.nic.` and an id. The tool took it for somebody's and kept the group. Now the template names the card (`customNetworkInterfaceName`), and it is ours when it hung on the endpoint right after our request.
- **`createdTime` is there for each thing**, and lay between our request and its answer. Nothing of Azure's own stood in the group.
- **The log** shows each act as `Started`, `Accepted` and `Succeeded`, and came 1 to 3 minutes late. The caller is a mail address for a person and an object id for an identity. The copy holds no claims; whether the real entries do is not known here **[T]**. Without them the old code would have failed every good half: it knew the person by the object id alone, so its own deletion would have been the act of another hand. Now the name of the sign-in counts as the person too; it is read with the subscription, is never shown and never stored.
- The deletion of the machine was over 10 seconds after it was asked for.

**As guessed:** the shapes of the list of things, of the endpoint's answer and of the log; names and letter case (`resourcegroups` comes in both cases, and the tool compares in small letters); the times with more digits than three. **Not as guessed:** the two parts of the rules, the holder and the name of the card, three entries for an act in place of two, the caller of a person. The stand-in now answers as Azure did. **Not seen yet:** a good half, the entries of our two identities, the word of the machine, and the fields of the rules.

## The tool of the mesh campaign (AZ r2, 2027-01-02)

**A case straight from a drawing.** `burst_run.py wing --way machine --foil FILE.foil --point speed=7 alpha=3 water=salt water-temp=15 ...`, or `--project FILE.cfdw --point ...` for its accepted design. The words are those of `cfd-run run`: `refine`,
`first-cell-um`, `cl-band`, `cd-band`, `max-iterations`. The result comes home as the one run of a new project, `project.cfdw` in the folder of the run. Its row says "Solved in Azure. Compared with nothing", and no figure of a run of this computer stands
beside it. A project that holds a run of this computer is still compared, without `--point`.

**The row holds what was given** (`CfdRunSettings`, Ruling 471): the cap of steps, the refinement, the first cell, the two bands. With them Retry and the collect build the same case again. An older row without them is refused, as before.

**Before a cent is spent** the product makes the mesh here in memory. It counts the cells, reads the lean, and refuses what the app would refuse after the solve: a tip that the mesh squares off by over 3 mm, and a winglet past the warning. The one watched
winglet of Ruling 459 needs the word `watched-winglet=yes`. The app itself still has no way round the hold. Not seen here: whether checkMesh passes, since that runs in Azure.

**The time limit follows from the case:** cells x (1.00e-5 s + steps at most x 3.49e-6 s), 15 minutes for the upload, rounded up to ten, and never over 440. Measured on run 4b71cb31, one wing on F16as_v7: 16.8 s a step in the first hundred, 1.7 s at the end, 6.1 s on average. A wing that does not settle stays at the early rate, so that one is counted. A wing of 4.9 million cells gets 440 minutes: about 1,500 steps at the early rate, all 2,000 at the average. `assume:` a step costs by its cells alone, and the
same on D32ads_v6; the next runs measure both, and if it is wrong, the deadline ends a solve. The highest cost is computed from this limit. Nothing goes over 440 minutes ($9.78), because our own cap for a wing is $10, inside the human's $500 for M5 (Ruling 479); the tool then says how many of the steps
fit. The wing's own limit of $6.77 is therefore that cap now. The wing of 255 minutes in the table above is the one of the proof.

**A solve that its deadline ends** brings the last time that it wrote: the node puts the parts together, 5 minutes at most. The run is Failed, and its row names the step whose fields are in the case folder. A wing writes every 500 steps. When the putting together fails, or a field is cut, no field goes home and the row says so: the node and this computer each count the values of a field and look for its last line.

**The node makes the mesh of a wing itself**, with the product's own mesher. It does so only after every file of the case had the size and the SHA-256 of the sealed request; then it vouches for the dictionary and the drawing, and the mesher holds the folder against them once more. A case that differs starts nothing. **A step that was refused says why:** the reason stands in `result.json` and in `log-mesh.gz`, and the line `8.` of the tool prints it. Only a request that cannot be read at all sends nothing home, since it names no run.

**Before a paid start of a kind, the free trial solves a case of that kind** (Ruling 490): `.github/workflows/azure-node-trial.yml` solves a section, and then meshes and solves the wing of `tools/azure/sample-wing` until its deadline.

**What counts as solved**, written before the first start (Ruling 469): Converged before the highest count of steps, 2000 for a wing with the product's own settings, and the last y+ gate passed. What the clock ended is `out-of-time`, with its last step and residual; everything else that came home is a stall (`burst_run.falls_short`). It is kept as `stalled` with its reason, never as `home`.

**The queue** is `tools/azure/campaign.jsonl`; `campaign.py list`, `next`, `ended`, `read`, `set`. After each case nothing starts until somebody said `read`. A line with `after` also waits until the cases that it names are `home`; a stall holds it until a ruling changes the line. A point holds only the fixed words above, as `name=value`. `--spent` may not be lower than what this computer wrote down of its runs. One case at a time, by its own name: `--send --approve NAME:CAP`. Nothing starts by itself. Each start and end changes the file, so the Coordinator commits it with the evidence.

## Sources

Read on 2027-01-01. What stands in quotes is copied from the page, without its links.

| | Sentence | Page |
|---|---|---|
| S1 | "Shuts down the virtual machine and releases the compute resources. You are not billed for the compute resources that this virtual machine uses." | <https://learn.microsoft.com/en-us/rest/api/compute/virtual-machines/deallocate?view=rest-compute-2025-04-01> |
| S2 | Stopped: "This state can be result of invoking the `PowerOff` API operation or invoking shutdown from within the guest OS." Billing: "Billed". Deallocated: "Not billed", but "Some Azure resources, such as Disks and Networking continue to incur charges." | <https://learn.microsoft.com/en-us/azure/virtual-machines/states-billing> |
| S3 | "For this release, you can only apply private link management access at the level of the root management group. This limitation means private link access is applied across your tenant." | <https://learn.microsoft.com/en-us/azure/azure-resource-manager/management/create-private-link-access-portal> |
| S4 | "When you assign roles or remove role assignments, it can take up to 10 minutes for changes to take effect." | <https://learn.microsoft.com/en-us/azure/role-based-access-control/troubleshooting> |
| S5 | `AzureResourceManager`: "Outbound", regional "No". `Storage`: "This tag represents the service, but not specific instances of the service." | <https://learn.microsoft.com/en-us/azure/virtual-network/service-tags-overview> |
| S6 | "These cloud-init configurations are run on first boot once the resources have been provisioned by Azure." "if errors happen during execution of the configuration processing or scripts when cloud-init is processing the custom data, that's not a fatal provisioning failure." "The size can't exceed 64 KB." | <https://learn.microsoft.com/en-us/azure/virtual-machines/linux/using-cloud-init>, <https://learn.microsoft.com/en-us/azure/virtual-machines/custom-data> |
| S7 | "All code/scripts running on a virtual machine can request and retrieve tokens for any managed identities available on it." | <https://learn.microsoft.com/en-us/entra/identity/managed-identities-azure-resources/how-to-use-vm-token> |
| S8 | Role `40c5ff49-9181-41f8-ae61-143b0e78555e`. On machines: `read`, `instanceView/read`, `start`, `restart`, `powerOff`, `deallocate`. `Microsoft.ComputeSchedule`: `register`, and at `locations/` `virtualMachinesSubmitStart`, `SubmitDeallocate`, `SubmitHibernate`, `ExecuteStart`, `ExecuteDeallocate`, `ExecuteHibernate`, `CancelOperations`, `GetOperationStatus`, `GetOperationErrors`. Also `Microsoft.Authorization/*/read`, `Microsoft.Resources/deployments/*`, `Microsoft.Insights/alertRules/*`, and actions of services that are not in this group. No data actions | <https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/compute> |
| S9 | "For simple schedules, the start time is the first occurrence". "Sometimes, the timestamp for the triggered run might vary up to 1 minute from the scheduled time." The identity's audience is by default "`https://management.azure.com/`" | <https://learn.microsoft.com/en-us/azure/connectors/connectors-native-recurrence>, <https://learn.microsoft.com/en-us/azure/logic-apps/authenticate-with-managed-identity> |
| S10 | `retailPrice`, Consumption, `westus3` or Global: the machines above; P10 LRS Disk 17.92 a month; Standard IPv4 Static Public IP 0.005 an hour; Standard Private Endpoint 0.01 an hour, its data 0.01 a GB; Hot LRS Data Stored 0.0184 a GB and month; Standard Data Transfer Out 0 to 100 GB, then 0.087 a GB; Logic Apps Consumption Built-in Actions 0.000025 each | <https://prices.azure.com/api/retail/prices> |
| S11 | "Learn how to automatically shut down virtual machines (VMs) in Azure." The word *deallocate* is not on the page, nor in the text on this schedule in the other two | <https://learn.microsoft.com/en-us/azure/virtual-machines/auto-shutdown-vm>, <https://learn.microsoft.com/en-us/azure/templates/microsoft.devtestlab/2018-09-15/schedules>, <https://learn.microsoft.com/en-us/cli/azure/vm?view=azure-cli-latest> |
| S12 | "Schedule deallocate operation for a batch of virtual machines at datetime in future." The resource form has only versions that end in `-preview` | <https://learn.microsoft.com/en-us/rest/api/computeschedule/scheduled-actions/virtual-machines-submit-deallocate?view=rest-computeschedule-2025-05-01>, <https://learn.microsoft.com/en-us/azure/templates/microsoft.computeschedule/scheduledactions> |
| S13 | "Secure by default model and be closed to inbound traffic when used as a frontend. Allow traffic with network security group (NSG) is required" | <https://learn.microsoft.com/en-us/azure/virtual-network/ip-services/public-ip-addresses> |
| S14 | `ipConfigurations`: "A list of IP configurations of the private endpoint." `privateIPAddress`: "A private ip address obtained from the private endpoint's subnet." | <https://learn.microsoft.com/en-us/azure/templates/microsoft.network/privateendpoints> |
| S15 | "This feature is supported on all managed disk types used as OS disks and Data disks, NICs, and Public IPs" | <https://learn.microsoft.com/en-us/azure/virtual-machines/delete> |
| S16 | "Activity log entries are usually available for analysis and alerting within 3 to 20 minutes of the event occurring." "Requests that Azure Resource Manager rejects during authentication or authorization before an operation starts don't generate Activity Log entries." "Azure retains activity log events for *90 days* and then deletes them." | <https://learn.microsoft.com/en-us/azure/azure-monitor/fundamentals/activity-log> |
| S17 | "It automatically encrypts data stored on Azure managed disks (OS and data disks) when it persists data on the storage clusters." "It doesn't encrypt temp disks or disk caches." | <https://learn.microsoft.com/en-us/azure/virtual-machines/disk-encryption-overview> |
| S18 | F16as_v7: 16 vCPUs, each "mapped to a full physical core", 64 GiB, no local storage. "Generation 1 VMs: Not Supported". "This VM series will only work on OS images that support NVMe." | <https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/compute-optimized/fasv7-series> |
