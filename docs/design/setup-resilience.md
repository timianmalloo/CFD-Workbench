---
id: design-setup-resilience
title: "Design: setup resilience — from any starting state to a working 3D solve, or one plain next step"
type: design
status: active
owner: "@pc-laptop-leader"
phase: design
tags: [setup, wsl, openfoam, windows, arm64, resilience, solver]
links:
  - { to: design-guided-solver-setup, rel: refines }
  - { to: rulings, rel: depends-on }
review-by: "2027-01-31"
summary: >-
  Nineteen starting states of a Windows 11 computer, what Solver setup does in each today, and what it should do.
  Worst: setup never gets past "Restart needed" when Windows runs in most languages other than English, and
  "Try this step again" never tries the step again. Slices 1 to 3 are one round; three slices stay open. Section 6 holds the
  Security lens's decision on the updates of the solver's Linux (FR-243): frozen, updated only by the app.
---

# Design: setup resilience

**Goal (product owner, 2026-12-31).** A person on a Windows 11 x64 or ARM64 computer reaches a working 3D solve, or a
plain sentence that says what is missing and the one next step, from any starting state.

**Status.** Ruling 441 D4 cleared the slices; slices 1 to 3 join as one round. In sections 2 and 3, "today" and the line numbers mean
the code before the round, at commit 87bdef13. Section 4 says what the round changes.

## 1. How this was checked

| Mark | Meaning |
|---|---|
| **P** | Observed on 2026-12-31: a throwaway program drove the real `SolverSetupService`, `SetupExecutor`, `StepSelector` and classifier over the stub computer of the tests (`tests/Shared/SetupStubWorld.cs`). It is not in git; the checks of the round replace it. |
| **R** | Verified by reading our code at the line given. |
| **W** | Verified by reading the current source or documents of WSL, Windows, apt or GitHub (section 7). |
| **I** | Inferred. Nobody has seen it. |

Nothing was installed or changed on a computer for this document or for the round. No computer without WSL was available, so no row about a
real first installation is observed.

Files: `HS` = `src/CfdWorkbench.Analysis/SolverSetup/HostSurvey.cs`, `EX` = `SetupExecutor.cs`, `AD` =
`WindowsSetupAdapters.cs`, `LA` = `SolverLauncher.cs` (same folder); `SEL` = `src/CfdWorkbench.Core/SolverSetup/StepSelector.cs`,
`CAT` = `RouteCatalogue.cs` (same folder); `UI` = `src/CfdWorkbench.Desktop/SolverSetup/SolverSetupView.axaml.cs`.

## 2. Ranking

Likelihood (L) and damage (D) run from 1 to 5. Both are the author's judgement (**I**); no user data exists. Damage 5 means
that no action in the app helps and nothing says what to do. States S1 to S19 are those of section 3.

| Rank | Dead end | L | D | L x D | States |
|---|---|---|---|---|---|
| 1 | "Restart needed" for ever, though WSL works: the survey looks for the English words "Default Version: 2" | 4 | 5 | 20 | S1, S2, S19 |
| 2 | After any failure, "Try this step again" only looks at the computer again; the failure screen stays and the step never runs | 5 | 3 | 15 | all failures |
| 3 | An interrupted or locked package install fails as "an error CFD Workbench does not recognise" on every try | 3 | 4 | 12 | S7, S14 |
| 4 | A wrong cause sends the person the wrong way: "no internet" for a proxy or a server fault, "no longer offered" for a network fault, "did not match" for a full disk | 4 | 3 | 12 | S11, S12 |
| 5 | WSL gives no answer in 2.5 s: setup asks for the administrator and a restart, although WSL is on | 2 | 5 | 10 | S13 |
| 6 | The restart is not done yet, but setup goes on, downloads 388 MB and then blames the firmware | 3 | 3 | 9 | S4, S15 |
| 7 | "Ready" stays on the screen after the private Linux is gone | 2 | 4 | 8 | S9 |
| 8 | Setup blocked by an organisation: the text sends the person to SU2, and the SU2 route sends them back | 2 | 4 | 8 | S10 |
| 9 | An old WSL: nothing says "update WSL" | 2 | 4 | 8 | S3 |

Rank 2 has a way out that nothing tells: close and reopen the app. Rank 1 has none in the window. That is why rank 1 comes
first even though rank 2 meets more people.

## 3. The starting states

### S1. No WSL

- **Today.** `wsl.exe --status` fails, so WSL counts as off (HS:57-68, **R**). Setup runs `wsl.exe --install --no-distribution`
  through the administrator prompt and asks for a restart (AD:314-332, EX:563-569, **R**). WSL returns 0 when a restart is
  still needed (**W**), as the note at AD:309 assumed.
- **The person sees.** One prompt, then "Restart Windows, then open CFD Workbench and continue setup." In English this then
  goes on (existing check `SetupExecutor_Stub_WslNotEnabled_OneElevatedStep_RestartThenResume`). In most other languages see S19.
- **Should.** The same, in every language. When WSL needed no restart, setup should not ask for one.
- **Resume.** Yes in English; no in S19.
- **Proof.** Slice 1 checks; then one real computer that never had WSL (section 5).

### S2. WSL 1

- **Today.** Two cases. (a) The default version is 1: setup counts WSL as not ready, although it imports with `--version 2`
  and never needs the default (SEL:404, EX:553, AD:176, **R**). It prompts and asks for restarts without end (**P**). (b) A Linux
  with setup's name runs under WSL 1: setup stops with "setup did not make it" (EX:589, **R**), and a run says "move it to
  WSL 2" (`RunCopy.cs`, COPY-1031), which setup cannot do.
- **Should.** (a) Ignore the default version. (b) Say that this Linux is in WSL 1 and offer to make the tested one beside it.
- **Resume.** No today.
- **Proof.** A check: status text "Default Version: 1", no prompt, setup reaches Ready.

### S3. An old WSL

- **Today.** No WSL version is read (**R**). An import that fails with "requires an update to its kernel component, 0x1bc" is
  shown as "Windows could not create the private Linux. Try this step again" (AD:388, **P**). An old WSL may ignore
  `WSL_UTF8`; its text then arrives with a zero after each letter and even 0x80370102 is not recognised (**P** for the
  classifier, **I** for which versions do it).
- **Should.** Read the version and say "Windows' Linux part is too old. Update it", with one button that runs
  `wsl.exe --update`. Decode the output of every `wsl.exe` call as the survey already does (HS:31-55).
- **Resume.** Yes, once the update has run.
- **Proof.** Classifier checks with the recorded texts, in UTF-8 and in UTF-16.

### S4. Virtualization off, or the Virtual Machine Platform off

- **Today.** The survey can say "on" or "not known", never "off" (HS:316-328, **R**), so the row "Virtualization is off in
  firmware" never shows. WSL still prints version 2 and returns 0 when its virtual machine part is missing; it only adds a
  sentence (**W**). Setup therefore downloads 388 MB, and only the import fails. The cause and the steps for the firmware are then
  right for 0x80370102 and `HCS_E_HYPERV_NOT_INSTALLED`, but `HCS_E_SERVICE_NOT_AVAILABLE` becomes "could not create the
  private Linux" (AD:366-391, **P**).
- **Should.** Decide before the download. Part missing: turn it on (step 1). Part there but the firmware off: show the
  firmware steps. The steps name Intel and AMD menus; an ARM64 computer needs its own text.
- **Resume.** Yes, after the restart; the image is kept.
- **Proof.** Survey checks with the service absent and with the firmware flag off; no download in either.

### S5. No distribution

- **Today.** This is the normal path: setup brings its own Linux (**R**; existing check
  `SetupExecutor_Stub_CleanComputer_EveryStepRunsOnce_Ready`).
- **Proof on a real computer.** Section 5: a hosted x64 runner starts in this state.

### S6. Another distribution is the default

- **Today.** Works. Every call names its distribution with `-d` (AD:223, **R**), and setup touches no other (EX:899-900, AD:229).
- **Should.** No change.

### S7. A half-finished or interrupted installation

- **Today.** An interrupted download starts again from zero (AD:147-151, **R**). An interrupted import is removed and done again
  (EX:635-644; existing check `SetupExecutor_Stub_StopAtEachStep_ResumeSkipsWhatIsDone`). An interrupted package install is a dead
  end: apt answers "dpkg was interrupted", setup shows the "does not recognise" text, and the same on each later try (**P**).
  Cleaning up runs only when the import was in the same run (EX:882-885), so the broken Linux stays. Its remedy, "Remove what
  setup installed", is on the Ready screen only (UI:569, **R**).
- **A download that stalls.** The 15-minute limit covers the wait for the first answer only; after that nothing ends a silent
  download except Stop (AD:83-104, **I** from the .NET rule for `ResponseHeadersRead`).
- **Should.** In a Linux that setup made: finish the packages (`dpkg --configure -a`) and try once more; if that fails, make the
  Linux anew without asking the person anything. Continue a download where it stopped. End a silent one after a limit.
- **Resume.** Partly today.
- **Proof.** A stub whose install fails with each dpkg text once: the run ends Ready.

### S8. OpenFOAM is missing

- **Today.** Setup installs it, with the version and the hash pinned (EX:739-803, **R**). In a hand-made Linux that has the
  expected name, setup only reads; it stops with "a different OpenFOAM build" (EX:742-747).
- **Risk for everybody.** One publisher serves one pinned version. If it goes, every new setup stops, and the text only asks for a
  report (CAT:127). On 2026-12-31 both image addresses and the key address answered 200; the package itself was not fetched.
- **Should.** Keep the pins. A weekly job asks for every pinned address and is red before a person is.
- **Proof.** That job.

### S9. OpenFOAM has a wrong version, is broken, or was removed after setup

- **Today.** "Ready" comes from stored check results only (SEL:127-163). After the Linux was removed by hand and a new look at the
  computer, the screen still says Ready (**P**). A run then refuses with "not on this computer. Open Solver setup"
  (`CfdRunSubstrateFactory.cs:79`, **R**), and Solver setup says Ready: a circle.
- **Should.** Ready needs the Linux of the check in the newest survey. If it is gone, setup shows the step that makes it.
- **Resume.** No in the window: Ready offers no step. The console `solver-setup run` does repair it (**I**).
- **Proof.** A selector check: Ready results, a survey without that Linux, the screen is not Ready.

### S10. No administrator rights, or an organisation blocks WSL

- **Today.** Without rights, Windows asks for another person's password; closing it gives "You chose No. Nothing changed" and
  "choose Yes" (AD:328-331, CAT:115, **R**). The policy hint is read from a key that WSL does not use: WSL reads
  `HKLM\Software\Policies\WSL` (**W**), we read another path (HS:305). Nothing uses the hint anyway, and no code gives the
  cause `win.policy-blocked` (**R**). Its text says "Choose SU2 under Other options"; that route answers "This app does not run
  this route's steps yet. Choose the WSL route" (UI:903-908, **R**).
- **Should.** Say before the prompt that this step needs an administrator, and offer a text to send to that person. Read the
  right key and stop at once with "Your organisation has turned WSL off". Never name a route that the app cannot run.
- **Resume.** Yes, when the administrator has done it.
- **Proof.** Survey check for the key; a copy check that no cause names a route outside `SetupExecutor.RoutesRun`.

### S11. No network, or a proxy

- **Today.** Every answer other than success is "No internet connection": 407 (proxy wants a sign-in), 404 (file gone) and 503
  (server fault) (AD:88-92, **P**). Inside Linux, `apt-get update` can end with success and a warning when it reached nothing;
  setup then says that OpenFOAM is "no longer offered by its publisher" and removes the Linux it had made (EX:729-733, **P** for our
  side, **W** for apt: 2.7.14 only warns when a server cannot be reached, and ends with 0). "Temporary failure resolving" is not recognised (AD:376, **P**). The survey never looks for
  a proxy (HS:177).
- **Should.** Separate four causes: no network, a proxy that wants a sign-in, the server's fault, the file is gone. Make apt fail
  when it reached nothing. Keep the Linux after a network fault. WSL can pass on the proxy of Windows (**W**); whether that
  reaches our calls is not checked.
- **Resume.** Yes; today the import is done again.
- **Proof.** Adapter checks for each status; a stub with the apt warning gives a network cause and keeps the Linux.

### S12. The disk is full

- **Today.** Setup asks for 4 GB before the download (EX:595-597, **R**). A disk that fills during the download gives "The download
  did not match the tested file" (AD:142-145, **R**). With the image already there, no space is checked before the import
  (EX:592-593). The import error 0x80070070 becomes "could not create the private Linux" (**P**). When the notes of setup cannot be
  written, the run ends with an error that no screen shows (EX:945, UI:967-993, **R** that nothing catches it).
- **Should.** One cause, `disk.low`, with the number of GB to free, at each of these places.
- **Resume.** Yes after freeing space.
- **Proof.** Adapter check with a stream that ends in a disk-full error; a check with a kept image and little space.

### S13. The distribution is stopped, or WSL does not answer

- **Today.** Stopped is normal: a call starts it (**R**). Silent is not handled. The survey waits 2.5 s per call and then records
  "not known" (HS:199-209). Setup reads "not known" as "off": it shows "Turn on WSL", prompts, and asks for a restart, also on a
  computer that was Ready (SEL:404, EX:553, **P**).
- **Should.** Three answers, not two: on, off, no answer. For no answer: wait longer once, then say "Windows' Linux part does not
  answer. Restart Windows", with no prompt. `wsl --shutdown` would also stop other Linux work of the person, so the app offers it
  only with that warning.
- **Resume.** Yes after a restart.
- **Proof.** A stub with no answer: no prompt, the new text, and Ready results are kept.

### S14. Linux has updated itself (FR-243)

- **Today.** Setup leaves the automatic updates of Ubuntu on; no code names them (**R**). Two effects. While they run, they hold
  the package lock, and the install fails with the "does not recognise" text (**P** for the text, **I** for how often). Later,
  they change packages under a solver that was checked (Ruling 383, X-9, saw this).
- **Should.** The Security lens decides between frozen and patched; this document does not. Either way, setup waits for the lock
  (`DPkg::Lock::Timeout`) and names it.
- **Resume.** Yes; a later try works when the lock is free, but nothing says so.
- **Proof.** A stub with the lock text once, then success.

### S15. A restart is pending

- **Today.** Before the restart, WSL can already print version 2. Setup then skips step 2, and this skip hides the note "waiting
  for a restart" from the next step (EX:559, EX:571-580, EX:953-960; the same rule at SEL:411-414). It downloads the image, the
  import fails, and the text blames the firmware (**P**). That WSL prints this before the restart is **I**.
- **Should.** The note counts until Windows has really restarted: compare the time of the last start of Windows with the time of
  the note. This needs no registry key and also ends the case where another update keeps "restart pending" set.
- **Resume.** Yes.
- **Proof.** A check: step 2 done, no restart since, status prints version 2; no download, "Restart needed". After a later start
  time: goes on.

### S16. ARM64 against x64

- **Today.** The image and the package are chosen by the processor, and the package's processor is checked (CAT:287-300, EX:772,
  **R**). ARM64 was proved on one laptop. x64 is not verified (Ruling 340).
- **Should.** No change of code. x64 needs a run (section 5).

### S17. A path with blanks or other letters

- **Today.** Blanks work: the app's own folder has one, and paths go as single arguments (AD:176, **R**; `allowSpaceInFileName`,
  `SolverLauncherPolicy.cs:80`). A letter such as "ë" was seen to work for the 2D case (`RunSetupRefusals.cs`, note of
  2026-12-16), not for 3D. An account name with an apostrophe is refused by name before a run, but the setup's own test does not
  ask that rule (LA:296-317, **R**); it would fail as "this is an app fault" (**I**).
- **Should.** The setup test uses `RunSetupRefusals.CheckRunsFolder` on its folder and shows that text.
- **Proof.** A launcher check with such a folder.

### S18. "Ready" is not yet a 3D solve

- **Today.** The test of setup runs a small 2D case on one processor (LA:296-357, **R**). A wing also needs `decomposePar` and
  `mpirun` (`ICfdRunSubstrate.cs:336-351`). Setup never starts them. The Gmsh route needs `/usr/bin/gmsh`, which setup does not
  install (CAT:442-446, **R**).
- **Should.** The test starts `mpirun` on two processes once. The Gmsh route is not offered where Gmsh is missing.
- **Proof.** The hosted run of section 5 ends with a small 3D case, not with the word Ready.

### S19. Windows in another language

- **Today.** The survey looks for "Default Version: N" (HS:26-28). WSL translates this line. Of its 22 translations only the two
  English ones match (**W**). In the other 20, a working WSL 2 gives "version not known", and setup counts that as not ready
  (SEL:404, EX:553). Result over four restarts: prompt, restart, restart, prompt, restart, restart; no download ever
  starts (**P** for German and French text). In the window there is not even a button to go on: the restart screen has only "I'll
  restart later" (`SolverSetupView.axaml:241-252`, **R**).
- **Not affected.** The list of distributions: WSL prints its heading and states in English in every language (**W**).
- **Should.** Never read a translated sentence. See slice 1.
- **Resume.** Never.
- **Proof.** Slice 1 checks.

### Across all states: the button after a failure

"Try this step again" calls the survey, not the step (UI:89). The newest step is still the failed one, so the failure screen stays
(SEL:260-270), and that screen has no other button that runs a step (UI:318-320). Observed: one failed download, the cause removed,
three presses, still "No internet connection", one download tried in all (**P**). A new start of the app shows the step again,
because it opens a new session.

## 4. The slices

Each slice is red first, uses the stub computer, and changes no real computer.

| Slice | Removes | State |
|---|---|---|
| **1. WSL is judged without words and without a clock** | rank 1, 6 | this round |
| **2. The button does what it says** | rank 2 | this round |
| **The text for a blocked organisation** | rank 8 | this round |
| **3. The install heals itself; causes are true; no answer is not "off"; Ready needs its Linux** | rank 3, 4, 5, 7 | this round |
| **4. The solver's Linux is frozen and hardened** (FR-243, section 6) | S14 | open, next after this join |
| **5. An old WSL is named, and updated by one button** | rank 9 | open |
| **6. A computer that is not ours** (the hosted x64 job of section 5, with a small 3D case at the end) | S5, S16, S18 | open |

### Is WSL ready? One rule

`WslReadiness.Judge` in Core answers Off, No answer, Restart needed or Ready. The window, the executor and the read-only check of an
existing Linux all ask it.

1. **Restart needed.** Setup's note of a restart holds until Windows has shown that it restarted. No clock is asked. Two things must show:
   Windows' own boot number is another one (`KUSER_SHARED_DATA.BootId`, "incremented for each boot attempt by the OS loader", **W**), **and**
   either Windows waits for no restart, or it has been running for a shorter time than it already had in the boot of the note. Fast startup,
   sleep and hibernation do not bring that time back to the start (**I** for fast startup; the row below proves it). So the number alone can delay a Ready, but never pass over a restart that
   is still to come. The window writes the note when it shows the screen; the executor when it stops there.
2. **WSL turned on by hand, without a note.** Windows' "restart pending" sign asks for a restart, unless a WSL 2 Linux exists, which only a
   working WSL can have made. The sign can stay for ever, so it gets one restart. It asks again only after a look at which it was gone.
3. **Not confirmed.** WSL gave no answer, or an error. It is off only where it is not installed, which its service tells. Not confirmed is
   never Ready and never off: Windows is asked for nothing, and the tests stay valid until a look is answered again.
4. **Ready** needs exit code 0 and Windows' virtual machine service. If the service is missing, the window names it and step 1 adds it before
   the download.

No translated text is read. The checks hold 20 texts: the 19 different translations of WSL's 22 languages, and one with version 1. The
default version is not used: setup imports with `--version 2` and then accepts only a Linux that WSL lists as version 2.

### Ready needs its Linux

A start and a test of the solver are kept with WSL's registration id of the Linux they ran in, read before and after. A later look that
finds another id under the name, or none that can be read, drops them, and setup starts and tests the solver again. So a Linux that was
replaced by another of the same name is never Ready on the old one's test. Results that an older app kept have no id; the next look drops
them once.

What was done and tested in a Linux counts until a look finds that Linux gone, turned into WSL 1, or WSL off. A Linux of the same name that is
made anew is tested anew.

### What setup removes

Only a Linux that it can prove, now, to have made. Two things prove it, and both must hold:

1. **WSL's registration id.** Windows gives each registration an id of its own (the key's name under `HKCU\Software\Microsoft\Windows\CurrentVersion\Lxss`).
   An export does not carry it, and every import makes a new one. Setup reads it right after its import and writes it into its record before
   it writes anything into the Linux.
2. **Setup's mark.** A random number that setup writes inside the Linux (`/etc/cfd-workbench-setup-id`) and keeps in its record. Alone it
   proves nothing, for an exported and imported copy carries it along.

WSL must also keep the disk in setup's folder. If one of these does not hold, nothing is removed and nothing is written; the window says so,
and Technical details shows how the person removes it. A folder is deleted only when it is empty. An old record and a path are no proof.

- The id is read again right before each write into the Linux and, as the last thing, right before the removal.
- The solver counts as Ready only when its start and its test ran in one registration, the one that is there at the moment of asking:
  every reader reads the id again (one read of the registry). Otherwise the window looks again at start, and `solver-setup status` says to
  test again, or that it cannot tell. A store named with `--store` can only be read there.
- **Two moments stay open** (Ruling 450). In both, someone would have to remove setup's Linux and make another of the same name in setup's own
  folder within that moment.
  1. Between the end of the import and the first read of the id: setup would take the other Linux for its own, mark it, and could later remove
     it. How long this moment is stands in the record of every import (`registrationReadMs`, in milliseconds). Closing it is a backlog row.
  2. Between the last look and the command itself: WSL's commands take a name and no id, so the other Linux would be written to or removed.
- **Which removals ask.** Only the one that the person starts in the window asks first: it names the Linux, its folder and the second moment.
  These do not ask; each needs the same proof:
  - the cleanup after a failed, refused or stopped run, which removes the Linux that this run has just made;
  - the new import after one that was cut short, which first removes the unfinished Linux of that earlier import;
  - the command line: `solver-setup remove` names the Linux and its folder and then removes it, for the typed command is the answer.
- The import, its id and the mark are one unit, so a Stop takes effect after all three. If the app is killed in between, nobody can prove whose
  that Linux is, and the person removes it.
- A Linux that an earlier version made has neither. Setup uses it if the tested OpenFOAM is in it, as it uses one that was set up by hand, but
  writes nothing into it and does not remove it. The person is told so in one sentence, with what they can do.
- A mark that cannot be read is a cause of its own. It does not say that setup did not make the Linux.

### After a failure

The button looks at the computer again and then runs the step that failed, and no other. If the person had started all remaining steps,
the button says "Try again and go on with the remaining steps". The look itself starts and tests no solver. With firmware steps on the
screen it only looks. Stop, or closing setup, ends the whole plan: it is looked at before every step.

An interrupted package install is repaired once and tried once more. An outdated package list is refreshed, checked against the pins again, and
tried once more. (After "404 Not Found" and a refreshed list the install is called a second time; the first call installed nothing.) If the
repair fails, the failure offers "Remove what setup installed"; setup removes no finished Linux of an earlier run by itself
(Ruling 340). An unfinished import of an earlier run is the exception named above.

### Waiting (the product owner, 2026-12-31)

Where a person looks on, no clock ends anything. After five seconds the window says what is awaited and for how long, on every screen, with
Stop. What cannot be stopped half-way, the import and the removal of a Linux, says so and shows no Stop. A download without data also shows its size so far and offers "Try again", which goes on from what is here if the server allows it. It
goes on by itself when data comes. The whole file is checked against its pin at the end, the kept part included. If every byte is here already,
it is checked and used without asking the server.

Time limits stay where nobody can see the wait (the look at the start of the app, the console with `--json`), and on two short calls that no
Stop reaches: writing setup's id, and reading it before a removal.

### Notes that cannot be written

Setup starts nothing without its note. If the drive is full, the window says which drive and how many GB setup needs there. If the folder may
not be written to, it says that. The console prints the same line.

If the drive fills while a step runs, the record holds the step's start and not its end. Such an attempt counts as over as soon as no run is
going, so both start buttons work; the next run writes the missing end.

### Beliefs carried in the code

- Every import makes a new registration id. Read in WSL's source on 2027-01-01 (`DistributionRegistration.cpp`, `CoCreateGuid` in a loop until
  the key is new); this laptop's two entries have such ids. No import was made to see it. If a release kept the id, a copy of setup's Linux
  imported in its place would count as setup's again.
- **To be proved (row):** a shutdown with fast startup keeps the boot number, and the fixed address `0x7FFE02C4` holds it on x64 too. Read so
  far: this ARM64 computer, where it equals the number in the registry. Proof: one shutdown with fast startup and one restart on an x64 and on
  an ARM64 computer, each with the number and the running time before and after. Until then nothing rests on it alone.
- WSL turned on by hand, not restarted, with the service present and no pending sign, reads as Ready. The import then fails with its error; it
  does not loop. Only a computer that never had WSL can show whether this state exists.

## 5. A computer to prove it on

| Candidate | WSL | Can prove | Cannot prove |
|---|---|---|---|
| GitHub `windows-latest`, free for a public repository | Windows Server 2025, WSL 3.0.5 installed, its default is WSL 2 (**W**) | S5 on x64 from no distribution to a 3D case; full disk, no network, a killed install, a removed Linux | S1, the restart, the administrator prompt (it runs as administrator with the prompt off, **W**), Windows 11 itself |
| GitHub `windows-11-arm`, free for a public repository | Does not work: the maintainers write that WSL 2 needs nested virtualization, which Azure's Arm64 machines do not have, and that WSL 1 fails there (**W**) | The survey, the texts, the stub checks | Any solve |
| An Azure x64 machine with nested virtualization | A clean Windows 11 | S1 with the restart, x64 | ARM64, for the same reason |
| A new or reset ARM64 laptop | Clean | S1 on ARM64 | — |

So a hosted runner is **not** a clean computer, but it is a good stand-in for "WSL is on, nothing else is". A public project tests
WSL 2 on `windows-2025` in its workflow (**W** that the workflow names it; its results per job were not read), so the first job of
slice 6 must prove this before anything rests on it. It has 14 GB of disk, which is enough for the 4 GB of setup.

**For the backlog row `clean-computer`:** its next step, "use a fresh Azure computer", can serve x64 only. ARM64 from nothing needs
a real computer.

## 6. The solver's Linux and its updates (FR-243)

**Decided by the Security lens, 2026-12-31: option C, with option A as its first step.** It is slice 4, after the join of this round.
Nothing of it is built.

- **Frozen.** Between the updates that the app leads, the Linux makes no network request: apt's timers, the automatic updates and the news
  of the login message are off, and a check proves it. A fingerprint of the packages is stored with each run. After 90 days a notice
  says so; it never blocks a run. An update takes apt, gpgv, ca-certificates, openssl and libc6 first, and then repeats the test.
- **Hardened.** Windows programs cannot be started from the Linux, and the Windows path is not appended (`wsl.conf`; setup writes none
  today). Solves run as a user without root rights, and root is used by setup only (today `-u root`, `ICfdRunSubstrate.cs:642`). That
  neither breaks a run is **I**: one real section run proves each, with a look at the MPI flag that root needs.
- **Later.** Limiting which Windows drives the Linux sees breaks the paths of today.
- **The words.** "The solver's Linux does not update itself, so results stay the same. Workbench updates it only when you say so, tests it
  again and records the change. Last updated: {date}."
- **Present users.** A Linux that setup made before gets these settings at the first look of the new version, after the person has read these
  words.

### The question as it was put


1. **Today:** Ubuntu's automatic updates stay on in the Linux that setup makes; Ruling 383 (X-9) saw packages change under the solver.
2. **What is at stake:** results that change without a trace; and the package lock, which can hold up a setup (S14).
3. **What the Linux is exposed to:** setup opens no port in it. It runs only our typed commands on our own cases, with case code switched
   off. It runs as root and can reach the person's Windows files. It needs the network only during setup.
4. **Option A, frozen:** setup turns the automatic updates off. Results stay the same. Holes in its packages stay open until a new setup.
5. **Option B, patched:** updates stay on. The app stores a fingerprint of the packages and repeats its test when it has changed. A run may
   meet a change in the middle, and two runs of one wing may differ.
6. **Option C, frozen, updated by the app:** as A, and the app offers "Update the solver's Linux" when no run is active, repeats its test,
   and stores the fingerprint with each run.
7. **Recommendation:** C, with A as its first step. Only there does a change have a moment, a consent and a record.
8. **OpenFOAM itself** is pinned by version and hash in all three; it changes only with a new pin.
9. **For every option:** a hand-made Linux is never changed; there the app can only show the fingerprint.
10. **Not verified:** which packages Ubuntu's updates take in this image, and whether the solver's libraries are among them.

## 7. Sources

Read on 2026-12-31.

- WSL source, `master`: [`WslClient.cpp`](https://github.com/microsoft/WSL/blob/master/src/windows/common/WslClient.cpp) (`Status`,
  the list, the end of `Install`), [`WslInstall.cpp`](https://github.com/microsoft/WSL/blob/master/src/windows/common/WslInstall.cpp),
  [`wslpolicies.h`](https://github.com/microsoft/WSL/blob/master/src/windows/inc/wslpolicies.h), and the 22
  [translations](https://github.com/microsoft/WSL/tree/master/localization/strings), entry `MessageStatusDefaultVersion`. This is the
  current WSL; an older one may differ.
- [`KUSER_SHARED_DATA`](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntddk/ns-ntddk-kuser_shared_data): `BootId`. Read here, it
  equals the number in the registry.
- apt 2.7.14, the version of Ubuntu 24.04: [`update.cc`](https://salsa.debian.org/apt-team/apt/-/blob/2.7.14/apt-pkg/update.cc) and
  [`debsystem.cc`](https://salsa.debian.org/apt-team/apt/-/blob/2.7.14/apt-pkg/deb/debsystem.cc).
- [WSL for companies](https://learn.microsoft.com/en-us/windows/wsl/enterprise): `autoProxy`.
- [GitHub-hosted runners](https://docs.github.com/en/actions/reference/runners/github-hosted-runners): sizes, administrator, prompt off.
- [Windows Server 2025 image](https://github.com/actions/runner-images/blob/main/images/windows/Windows2025-Readme.md), 20261213: WSL versions.
- [runner-images PR 14444](https://github.com/actions/runner-images/pull/14444) and
  [issue 14076](https://github.com/actions/runner-images/issues/14076): no working WSL on `windows-11-arm`.
- [setup-wsl workflow](https://github.com/Vampire/setup-wsl/blob/master/.github/workflows/test.main.kts): WSL 2 on `windows-2025`.

## 8. Not verified

- Any real installation on a computer without WSL, with WSL 1, with an old WSL, or with virtualization off.
- What `wsl.exe --status` prints and returns between the installation and the restart.
- How often the automatic updates of this Ubuntu image hold the package lock.
- That a shutdown with fast startup keeps Windows' boot number.
- Whether the proxy of Windows reaches our calls inside Linux.
- Whether an account name with an apostrophe fails as described.
- The new screens on a real computer in one of these states; the window checks press them over the stub computer.
