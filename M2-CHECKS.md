# Coast & Carry M2.1 verification

**31 December 2026 · Windows and Linux · 82 of 82 checks passed on each platform**

Both local runs used the code in [`2870885`](https://github.com/Luthando99/coast-and-carry-app/commit/287088548798f3c51eb660b225761465e08dc068). Each suite created and removed its own temporary PostgreSQL database. The manual checks used the persistent demo database.

| Platform | Integration checks | Chromium checks | Manual walkthrough |
| --- | --- | --- | --- |
| Windows | 76/76 | 6/6 | Existing M2 accounts, saved quote and customer privacy |
| Linux | 76/76 | 6/6 | Registration, offer, acceptance, sign-in and customer privacy |

## M2.1 regressions

The [API suite](tests/CoastCarry.Checks/Program.cs) keeps the original 71 checks and adds five name validation cases. A single supplementary letter, one emoji and an overlong name each return HTTP 400 without creating a session. Names with 2 and 48 supplementary letters round-trip intact.

The [browser suite](tests/CoastCarry.Checks/browser.cjs) runs against a separate disposable PostgreSQL database. It delays requests in Chromium to exercise the timing of real form submissions.

| Check | Observed result |
| --- | --- |
| B1 · Mover navigation | After two Back actions with both loads delayed, the old form submitted nothing. A fresh R4 000 offer and note reached only the second customer. The first request remained open. |
| B2 · Customer decision | Switching between two priced quotes invalidated an old confirmation. A new confirmation accepted the intended offer. |
| B3 · Reload during sign-out | The desk and stored session selector disappeared before the logout request completed. Reloading kept the mover signed out and the customer signed in. |
| B4 · Sign in again | A delayed logout completed for the old session. The new login survived a refresh. |
| B5 · Connection failure | The tab stayed signed out and showed a warning when the server could not confirm logout. |
| B6 · Name length | The form rejected one and 49 code points before sending a request and preserved a 48-letter name. |

## Windows walkthrough

### M2.1 with existing accounts

The Windows run used PowerShell 5.1, Node.js 24.24.0, npm 11.21.3 and Playwright 1.62.1. The [integration checks](LOCAL_DEVELOPMENT.md#running-the-checks) and all six [browser checks](LOCAL_DEVELOPMENT.md#browser-regressions) passed. Both runs reported successful database cleanup.

After the automated checks, we started M2.1 with `.\Start.cmd` and signed in to the existing M2 accounts in three separate Chrome tabs. All names and move details are fictional.

| Account | What we verified |
| --- | --- |
| Sam Demo | **My quotes** still showed **CC-1001** as **Accepted** at **R3 800** for five items from Durban to Johannesburg on 14 January 2027. |
| Coast & Carry Movers | **Mover desk** showed the same reference, status and amount. Refreshing Sam’s tab kept Sam signed in. |
| Jamie Demo | **My quotes** was empty. Opening `/#quotes/CC-1001` in Jamie’s tab showed **Request unavailable**. No customer details, route or price appeared. |

### Original M2 baseline

The original 71 checks passed on Windows and Linux. This earlier Windows walkthrough covers the first setup, the original offer and the restart test.

| Step | What happened |
| --- | --- |
| Setup | `.\Diagnose.cmd` built the solution and confirmed that the PostgreSQL login worked. The M2 settings, role and database were absent. `.\Start.cmd` launched the demo on port 5188. |
| Customer | Sam Demo registered and opened an empty **My quotes** list. The sample move received reference **CC-1001**. |
| Mover | Coast & Carry Movers registered with the invitation in a separate tab. The desk showed one requested move from Durban to Johannesburg on 14 January 2027, with a sofa and four boxes. |
| Decision | Sam received the **R3 800** offer and the note covering third-floor collection and sofa wrapping. After Sam accepted, the mover refreshed and saw **Accepted**. |
| Sign-out | Sam signed out and the mover stayed signed in. The app rejected an incorrect password. Signing back in restored Sam’s quote. |
| Restart | Both old sessions expired. Both accounts could sign back in and the accepted amount remained **R3 800**. |
| Privacy | Jamie Demo’s quote list was empty. Opening Sam’s reference in Jamie’s tab showed **Request unavailable** without displaying customer or quote details. |
| Automated checks | `.\Start.cmd check` reported that it removed the temporary test database and that all 71 checks passed. |

The earlier [M1.1 walkthrough](VERIFICATION.md#windows-walkthrough) used a separate database. Each database can issue CC-1001 independently.

## Linux verification

The source built with .NET SDK 10.0.405 on Linux with zero warnings and errors. PostgreSQL 17.12 ran on loopback in an isolated test environment. The project uses its existing locked Npgsql dependency.

- The M1.1 baseline passed all 41 checks before the account changes.
- The expanded suite covers registration, sign-in, mover invitation handling, role enforcement, session expiry and revocation, request validation, pricing and competing decisions.
- A Chromium walkthrough exercised customer registration, invitation-based mover setup, a R3 800 offer and acceptance in separate tabs. Both tabs retained the decision on refresh. A second customer could not view the quote. The original customer signed out, tried a wrong password and signed back in to recover the quote.
- The original M2 sign-in, customer registration and mover registration layouts were checked for horizontal overflow at 11 widths from 320 to 1 920 pixels. These were browser viewport checks on Linux.

## Repeat the checks

From the extracted root run `./Start.cmd check` in PowerShell after first setup. The console suite creates and removes a disposable PostgreSQL database. For the browser steps, follow [the two-tab walkthrough](LOCAL_DEVELOPMENT.md#try-both-sides-in-two-tabs). Run the [automated browser checks](LOCAL_DEVELOPMENT.md#browser-regressions) separately.

## Integration results

The M2.1 Linux run produced the following output. These results cover the local portfolio demo.

```text
PASS 01  Fresh setup offers mover enrolment
PASS 02  Short password rejected
PASS 03  Invalid email rejected
PASS 04  Registration does not take a role
PASS 05  A mover needs the invitation
PASS 06  Different origin refused
PASS 07  API requires the application header
PASS 08  /api/auth/register returns the expected role and protected cookie
PASS 09  Email uniqueness ignores case and outer spaces
PASS 10  /api/auth/register returns the expected role and protected cookie
PASS 11  /api/auth/register returns the expected role and protected cookie
PASS 12  Mover setup closes after registration
PASS 13  One enrolment only for the mover desk
PASS 14  Incorrect password denied
PASS 15  Unknown email denied
PASS 16  Selector alone is not a session
PASS 17  Tabs require a selector as well as cookies
PASS 18  Unique password hashes and one mover in PostgreSQL
PASS 19  Health reads PostgreSQL
PASS 20  App serves the quote form
PASS 21  Requests require a valid session
PASS 22  Identity comes from the server
PASS 23  A mover cannot submit as a customer
PASS 24  Client-supplied price rejected
PASS 25  Past date rejected
PASS 26  Empty inventory rejected
PASS 27  Quantity bounded
PASS 28  Other items require notes
PASS 29  Duplicate extras rejected
PASS 30  Malformed phone rejected
PASS 31  Null inventory rejected
PASS 32  Duplicate endpoints rejected
PASS 33  Unknown city rejected
PASS 34  New quote and reference
PASS 35  Internal estimate stays on the mover side
PASS 36  Identical retry reuses request
PASS 37  Reusing the ID with different details conflicts
PASS 38  Another customer cannot read the quote
PASS 39  A customer cannot offer a price
PASS 40  Cannot decide before pricing
PASS 41  Inventory and access survive the round trip
PASS 42  Sample suggestion is R3 690
PASS 43  Price must be positive
PASS 44  No fractions of a rand
PASS 45  Mover may adjust to R3 800
PASS 46  Offer cannot be silently replaced
PASS 47  Customer receives final amount and note
PASS 48  Mover cannot answer
PASS 49  Other customer cannot decide
PASS 50  Unknown decision rejected
PASS 51  Customer can accept
PASS 52  Final decision cannot be reversed
PASS 53  Simultaneous retries create only one quote
PASS 54  Lift, packing and assembly priced correctly
PASS 55  Exactly one concurrent offer wins
PASS 56  Concurrent accept and decline persist only the winning decision
PASS 57  Decline visible to mover
PASS 58  /api/auth/login returns the expected role and protected cookie
PASS 59  Re-login restores the same owner
PASS 60  Logout clears the session
PASS 61  Signing out leaves other sessions usable
PASS 62  Logout revokes the session on the server
PASS 63  Mover setup remains closed after restart
PASS 64  Old session expires after restart
PASS 65  /api/auth/login returns the expected role and protected cookie
PASS 66  /api/auth/login returns the expected role and protected cookie
PASS 67  Mover role survives restart
PASS 68  Restart cannot create a second mover
PASS 69  Final decision and quote survive API restart
PASS 70  One supplementary letter returns 400 without a session
PASS 71  One emoji returns 400 without a session
PASS 72  A name longer than 48 code points returns 400 without a session
PASS 73  Name with 2 supplementary letters registers intact after trimming
PASS 74  Name with 48 supplementary letters registers intact after trimming
PASS 75  Eight-hour session limit
PASS 76  Account requests are rate limited
Removed the temporary test database.
76 checks passed.
```
