# Requirements against code and tests, 2026-12-08

Read at commit 905dfce (0.8.25), requirements v0.59. Six readers traced chapters 4 to 11 of [requirements.md](../../requirements.md): for every numbered section, rule and acceptance scenario, where it is built, which test would fail if it broke, and whether the architecture and the design say the same. Two more agents then tried to refute every claimed gap. Reading only: nothing was built or run. Chapters 1 to 3, 12 and 13 hold no numbered rules and were not traced.

| Table | Scope |
| --- | --- |
| [ch04-06.md](ch04-06.md) | Core concepts, first-release scope, core user flows |
| [ch07-09.md](ch07-09.md) | Summary states and the network, content management, AI and reliability boundaries |
| [ch10-1-to-4.md](ch10-1-to-4.md) | §10.1 to §10.4, the agent platform |
| [ch10-5-to-9.md](ch10-5-to-9.md) | §10.5 to §10.9 |
| [ch10-10-to-12.md](ch10-10-to-12.md) | §10.10 to §10.12 |
| [ch11.md](ch11.md) | The acceptance scenarios |

**Result.** 685 rows. 47 gaps were claimed; 45 stand after the second read and 2 were refuted ([gaps-verified-1.md](gaps-verified-1.md), [gaps-verified-2.md](gaps-verified-2.md)). Nothing promised was found unbuilt. The session that ran the batch checked three of the standing gaps against the files itself (ch04-06-G1, ch10-1-to-4-G1, ch10-1-to-4-G2) and read the two code differences below; the rest rest on the two readers.

**What the standing gaps are.**

- **The code differs from the text, in two places**, both in quoting (§10.11.1). With no model configured, Send in the quote panel is on and the send is then refused with the reason; the text says sending is off (ch10-10-to-12-G4). A picture quote with no text is not marked against a model that cannot see images; the question is refused with the reason when sent (ch10-10-to-12-G5). Nothing is lost in either case. Each is the owner's choice: change the code, or reword the sentence to what is built.
- **One principle asks more than its detailed rules** (ch10-1-to-4-G3): §10.4.1 says every outbound request of a run is shown with its destination; the step details show tool steps, and the destination only on some. The detailed rules the owner accepted ask no more than is built.
- **About seventeen are documents behind each other or behind the app**: two UI wordings in the requirements that the app never used (“创建分支会话”, “总结当前会话”), "two local tools" against three, "five phases" against six, a design passage left behind by a later one, and the like. Each is a proposal to reword; a change to requirements or architecture is the owner's to confirm.
- **About twenty-five are rules with no test that would fail.** Many hold today only because the code does nothing in that case (a viewport kept through a resize, a name kept when naming fails). They are candidates for the fill list of the test line, not orders: each still has to pass the question whether a break would really go unnoticed and matter.

The verdict tables give each gap its evidence, with paths and lines, and its proposal.
