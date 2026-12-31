# Coast & Carry

![Coast & Carry — Moving made simple. Request, price and track moving quotes in one place. A teal moving truck overlooks the Durban beachfront.](docs/images/coast-and-carry-banner.png)

**A moving quotation app for South Africa** · Luthando Mtolo

A customer needs to move a sofa and four boxes from Durban to Johannesburg. The sofa has to go up a flight of stairs. How does the moving company price the extra work, explain what the offer covers and keep both sides looking at the same quote?

Coast & Carry takes the customer from a four-step request to a final decision. The mover gets a private estimate, reviews the access notes and sends a price. Both sides can check the result after a restart.

**Local demo · Milestone 1.1** · [41 of 41 checks passed](VERIFICATION.md) · [Setup guide](LOCAL_DEVELOPMENT.md) · [API reference](LOCAL_DEVELOPMENT.md#api-reference)

## One move, two views

The following example comes from a walkthrough with fictional details on 31 December 2026.

| Stage | What happened on CC-1001 |
| --- | --- |
| Customer request | Sam Demo requested a move from Newlands, Durban to Melville, Johannesburg for 4 January 2027. The notes flagged a bulky sofa. |
| Mover estimate | The API calculated R2 800 for the route, R440 for the inventory and R150 for one flight of stairs. Only the mover saw the **R3 390** estimate. |
| Offer | The mover quoted **R3 500** and included two movers, sofa wrapping and help on the stairs. |
| Decision | The customer accepted. The mover refreshed the request and saw the same decision. Customer B’s quote list stayed empty. |
| Restart | Customer A signed back in with a new code. The accepted R3 500 quote was still there. |

## How the app handles competing requests

- **A customer clicks twice.** A unique key pairs the customer with a request ID. Retrying the same move returns the first quote. Changing the details under that ID returns HTTP 409.
- **Two offers arrive together.** The database allows an offer only while the request is still open. One update succeeds and the other reports a conflict.
- **Two tabs send opposite decisions.** The database checks the owner and current status in the same update. The first successful decision is final.

The [integration tests](tests/CoastCarry.Checks/Program.cs) exercise these cases through HTTP against a temporary PostgreSQL database. They also check what a second customer can see and which actions each user can take.

## Run the demo on Windows

Use the .NET 10 SDK and a local PostgreSQL development server. The first dependency restore needs internet access. Open PowerShell in the folder containing `CoastCarry.slnx`.

1. **First setup only** — run `.\Diagnose.cmd` and follow the [setup guide](LOCAL_DEVELOPMENT.md#check-the-connection-before-first-setup). The diagnostic checks the connection without creating database objects.
2. **Start the app** — run `.\Start.cmd`. On first use, the setup creates the `coast_carry_app` role and `coast_carry_dev` database. Enter the local administrator password only at the hidden prompt. Later runs reuse the local configuration.
3. **Try both roles** — open [Coast & Carry](http://127.0.0.1:5187/) with the Customer A code. Choose **Try a sample move** and submit the request. Select **Open mover tab** and use the Mover code in that tab. Offer a price, then return to the customer tab to review it. The built-in sample has three flights of stairs, so its estimate is **R3 690**.
4. **Run the checks** — stop the app with Ctrl+C, then run `.\Start.cmd check`. The runner creates and removes a separate test database. See [the verification record](VERIFICATION.md) for the results.

## Code guide

| Layer | Implementation |
| --- | --- |
| Interface | [JavaScript](src/CoastCarry.Api/wwwroot/app.js), HTML and CSS for the customer form, quote history, mover desk and printable quotes |
| API | [ASP.NET Core and C#](src/CoastCarry.Api/Program.cs) for identity, access checks and HTTP endpoints |
| Pricing | [Domain rules](src/CoastCarry.Api/Domain/Quotes.cs) for routes, access, inventory, optional services and dates in South African time |
| Storage | [PostgreSQL schema](src/CoastCarry.Api/Data/001_quotes.sql) and [Npgsql queries](src/CoastCarry.Api/Data/QuoteStore.cs) for request details, pricing, ownership and status |

## Scope and privacy

Coast & Carry is a fictional portfolio project inspired by earlier freelance website work. It runs locally and uses temporary identities. A quote acceptance creates no booking, payment or outgoing message. Use only fictional contact details.

Keep the terminal codes private. The generated database password is stored in plain text outside the project in `%LOCALAPPDATA%\CoastCarry\local-v1.json`. Keep that file out of version control. This build is intended for a single developer’s machine. Public deployment would require individual accounts, secure credential storage and additional operational safeguards.

## Troubleshooting

For startup errors, existing database objects, settings or expired access codes, see [Troubleshooting](LOCAL_DEVELOPMENT.md#troubleshooting). The [development guide](LOCAL_DEVELOPMENT.md) also covers other operating systems and custom PostgreSQL ports.

The Durban illustration was generated for the prototype. [DM Sans](src/CoastCarry.Api/wwwroot/assets/OFL.txt), [Manrope](src/CoastCarry.Api/wwwroot/assets/Manrope-license.txt) and [Lucide](src/CoastCarry.Api/wwwroot/assets/Lucide-license.txt) notices are included.
