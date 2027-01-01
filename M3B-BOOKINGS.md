# Coast & Carry · M3B customer bookings

[Overview](README.md) · [Setup](LOCAL_DEVELOPMENT.md) · [M3A booking rules](M3A-BOOKINGS.md#rules-for-this-demo)

**Accepting a quote agrees the price. Sending a booking request asks the mover for a collection time.** Only a mover confirmation reserves the demo crew’s window. All records are local and fictional. No payment, notification or real move takes place.

## Walkthrough

Use an accepted sample quote for a future date. If you want to keep a particular quote free of bookings, try the screens up to **Cancel** and use a fresh sample for a complete run. Each quote can have only one booking, even after rejection.

1. In **My quotes**, open the accepted quote and choose **Book my move**. Check the date, collection and delivery suburbs, item count and agreed price.
2. Choose **Morning** (08:00–12:00) or **Afternoon** (13:00–17:00). Times are in South African Standard Time. **Fully booked** and **Closed** windows cannot be selected. Choose **Refresh times** to check again.
3. Select **Request booking**. Check the price, route, date and time in the review dialog. **Cancel** returns to the form. **Send request** saves the request in the demo database.
4. Look for a new **BK** reference and **Pending** status. Open **My bookings**, refresh, then reopen the same reference. **View quote** returns to the accepted quote, which now offers **View booking**.
5. Sign in as a different customer in a fresh tab. The original booking should be absent from the list. Opening its direct link should show **Booking unavailable**.

![A customer selects the morning window and reviews a five-item move](docs/images/08-collection-window.png)

## Reading a booking

| Status | What it means |
| --- | --- |
| Pending | The request is saved. The mover has yet to decide. Several customers may request the same window. |
| Confirmed | The demo crew has reserved this date and window. A second confirmation for that slot cannot succeed. |
| Rejected | The mover declined the request. The original quote remains accepted. To request a different date, start a new quote. |

Select **Refresh status** to see the latest decision. The [mover decision endpoint](M3A-BOOKINGS.md#contract) is available for testing. Mover booking controls, cancellation and rescheduling are outside this customer interface.

![Mobile My bookings list showing one rejected and one confirmed request](docs/images/09-my-bookings.png)

## How the picker works

The signed-in owner can call `GET /api/quotes/{number}/collection-windows` for an accepted quote. It returns only two values, for example `{"morning":"Taken","afternoon":"Open"}`. The server checks the date from the quote, its own clock and confirmed bookings. **Closed** takes precedence once the start time has passed. A missing session gives 401, a mover 403, an unknown or unowned quote 404, and a quote awaiting acceptance or declined 409.

The picker provides a snapshot. Sending the request checks availability again. If another customer gets the slot in the meantime, the form refreshes and shows the remaining choice. Only the collection window is submitted. The server obtains the agreed amount, date and route from the quote. If a response is lost, check **My bookings** or retry the same window to retrieve the saved result.

## Verification

| Run | Result |
| --- | --- |
| Linux, 1 January 2027 | Locked restore and build passed with .NET SDK 10.0.405. All 126 integration checks and 16 Chromium checks passed. Both runs removed their temporary PostgreSQL databases. |
| M3B Windows | Pending. Use a separate extraction. Stop the earlier local app before starting this build. Run [integration checks](LOCAL_DEVELOPMENT.md#running-the-checks), [browser checks](LOCAL_DEVELOPMENT.md#browser-regressions) and the walkthrough above. |
| M3A baseline | The [Windows and Linux results](M3A-BOOKINGS.md#verification-on-1-january-2027) cover the earlier 119 integration and six browser checks. |

The [integration suite](tests/CoastCarry.Checks/BookingChecks.cs) uses PostgreSQL and a controllable server clock to exercise the 08:00 and 13:00 boundaries. Seven new checks cover access, availability and cutoffs. The [browser suite](tests/CoastCarry.Checks/browser.cjs) uses Playwright 1.62.1. B1–B6 cover sign-in and quotes. B7–B16 cover booking eligibility, navigation, the saved reference, customer privacy, competing confirmations, retries after a lost response, both decisions, closed windows and delayed submissions. The all-closed screen uses a simulated availability response. Mover decisions go through the signed-in mover’s API. Layout checks include a 320-pixel form and a 360-pixel booking list and detail.
