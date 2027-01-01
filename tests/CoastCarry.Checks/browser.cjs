'use strict';
// Run through CoastCarry.Checks --browser with a disposable database and invitation.
const assert = require('node:assert/strict');
const { randomUUID } = require('node:crypto');
const { readFileSync } = require('node:fs');
const { chromium } = require('playwright');
const origin = process.argv[2];
assert.match(origin, /^http:\/\/127\.0\.0\.1:\d+$/);
const invitation = readFileSync(0, 'utf8').trim();

async function holdNext(page, pattern) {
  const gate = Promise.withResolvers();
  await page.route(pattern, async route => {
    await gate.promise;
    await route.continue();
  }, { times: 1 });
  return gate.resolve;
}

const act = (page, action) => page.click('[data-act="' + action + '"]');
const submit = (page, form) => page.click('#' + form + ' button[type=submit]');
const signedOut = async page => {
  assert.equal(await page.evaluate(() => sessionStorage.getItem('cc-m2-session') === null), true);
  assert.equal(await page.locator('#accessForm').isVisible(), true);
  assert.equal(await page.locator('#results, #priceForm, .username, #dialog > *').count(), 0);
};

async function register(context, name, role) {
  const page = await context.newPage();
  await page.goto(origin);
  await act(page, role);
  await page.fill('[name=displayName]', name);
  await page.fill('[name=email]', role === 'mover' ? 'desk@example.com' : randomUUID() + '@example.com');
  const password = randomUUID();
  await page.fill('#password', password);
  if (role === 'mover') await page.fill('[name=invitation]', invitation);
  await submit(page, 'accessForm');
  await page.waitForSelector(role === 'mover' ? '#results' : '#moveForm');
  return { page, password };
}

async function requestMove(page, contact) {
  await act(page, 'sample');
  await submit(page, 'moveForm');
  await submit(page, 'moveForm');
  await page.fill('#moveForm [name=name]', contact);
  await submit(page, 'moveForm');
  await submit(page, 'moveForm');
  return page.innerText('.eyebrow');
}

async function openQuote(page, ref) {
  await page.getByText(ref, { exact: true }).click();
  await page.locator('.work .desc').filter({ hasText: ref }).waitFor();
}

async function prices(mover, a, b) {
  const first = await requestMove(a, 'First Customer');
  const second = await requestMove(b, 'Second Customer');
  assert.notEqual(first, second);
  await act(mover, 'reload');
  await openQuote(mover, first);
  await mover.getByRole('link', { name: 'All mover requests' }).click();
  await openQuote(mover, second);
  const note = 'Second customer only';
  await mover.fill('[name=amount]', '4000');
  await mover.fill('[name=comment]', note);
  const offers = [];
  mover.on('request', req => {
    if (req.url().endsWith('/offer')) offers.push(new URL(req.url()).pathname);
  });

  // Keep both list loads outstanding after two Back actions. Even a queued
  // submit event on the previous form must not send a price to either customer.
  const pattern = '**/api/quotes';
  const releases = [];
  for (const hash of ['#desk', '#desk/' + first]) {
    releases.push(await holdNext(mover, pattern));
    await Promise.all([mover.waitForRequest(pattern), mover.goBack({ waitUntil: 'commit' })]);
    await mover.waitForURL(origin + '/' + hash);
  }
  const locked = await mover.evaluate(() => {
    const form = document.querySelector('#priceForm');
    const disabled = !form || !!form.closest('[inert]') || form.querySelector('[type=submit]').disabled;
    form?.requestSubmit();
    return disabled;
  });
  for (const release of releases.reverse()) release();
  assert.equal(locked, true, 'The stale price form is still interactive');
  await mover.locator('.work .desc').filter({ hasText: first }).waitFor();
  assert.deepEqual(offers, []);
  assert.equal(await mover.inputValue('[name=comment]'), '');
  await mover.getByRole('link', { name: 'All mover requests' }).click();
  await openQuote(mover, second);
  await mover.fill('[name=amount]', '4000');
  await mover.fill('[name=comment]', note);
  await submit(mover, 'priceForm');
  await mover.waitForSelector('.status.Quoted');
  assert.deepEqual(offers, ['/api/quotes/' + second.slice(3) + '/offer']);

  for (const [page, ref] of [[a, first], [b, second]]) {
    await page.click('header [href="#quotes"]');
    await openQuote(page, ref);
  }
  await a.waitForSelector('.status.Requested');
  assert.equal((await a.innerText('#main')).includes(note), false);
  await b.getByText(note, { exact: true }).waitFor();
  assert.equal(await b.innerText('.money'), 'R4 000');
  console.log('PASS B1  Back during two delayed loads cannot misdirect an offer or note');
  return second;
}

async function decisions(mover, page, original) {
  // Both offers belong to the same customer and could legally be accepted.
  await page.click('header [href="#plan"]');
  const other = await requestMove(page, 'Second Customer');
  await mover.getByRole('link', { name: 'All mover requests' }).click();
  await openQuote(mover, other);
  await submit(mover, 'priceForm');
  await mover.waitForSelector('.status.Quoted');
  await page.click('header [href="#quotes"]');
  await openQuote(page, original);
  const decisionsSent = [];
  page.on('request', req => {
    if (req.url().endsWith('/decision')) decisionsSent.push(new URL(req.url()).pathname);
  });
  await act(page, 'accept');
  // Change URL and confirm in the same turn before hashchange.
  await page.evaluate(ref => {
    location.hash = 'quotes/' + ref;
    document.querySelector('[data-act=yes]').click();
  }, other);
  await page.locator('.work .desc').filter({ hasText: other }).waitFor();
  assert.deepEqual(decisionsSent, []);
  await page.waitForSelector('.status.Quoted');
  await page.getByRole('link', { name: 'All my quotes' }).click();
  await openQuote(page, original);
  await act(page, 'accept');
  await act(page, 'yes');
  await page.waitForSelector('.status.Accepted');
  assert.deepEqual(decisionsSent, ['/api/quotes/' + original.slice(3) + '/decision']);
  console.log('PASS B2  A stale confirmation is ignored and a fresh decision succeeds');
  return other;
}

async function logout(mover, password, customer) {
  const pattern = '**/api/auth/logout';
  const login = async () => {
    await mover.fill('[name=email]', 'desk@example.com');
    await mover.fill('#password', password);
    await submit(mover, 'accessForm');
    await mover.waitForSelector('#results');
  };
  const signOut = async () => {
    await act(mover, 'account');
    await act(mover, 'logout');
  };

  // A reload before the server sees the POST must not recover the old desk.
  const release = await holdNext(mover, pattern);
  await Promise.all([mover.waitForRequest(pattern), signOut()]);
  await signedOut(mover);
  await mover.reload();
  await mover.waitForSelector('#accessForm');
  await signedOut(mover);
  release();
  await customer.reload();
  await customer.waitForSelector('.status.Accepted');
  console.log('PASS B3  Reload during logout stays signed out and leaves the customer signed in');

  await login();
  const releaseLate = await holdNext(mover, pattern);
  await Promise.all([mover.waitForRequest(pattern), signOut()]);
  await signedOut(mover);
  await login();
  const response = mover.waitForResponse(pattern);
  releaseLate();
  assert.equal((await response).status(), 200);
  await mover.reload();
  await mover.waitForSelector('#results');
  console.log('PASS B4  Delayed logout revokes the old session and preserves a new login');

  await mover.route(pattern, route => route.abort(), { times: 1 });
  await signOut();
  await mover.getByText(/Server logout could not be confirmed/).waitFor();
  await signedOut(mover);
  console.log('PASS B5  Failed revocation clears the tab and warns the user');
  await login();
}

async function names(context) {
  const page = await context.newPage();
  await page.goto(origin);
  await act(page, 'register');
  const requests = [];
  page.on('request', req => {
    if (req.url().endsWith('/register')) requests.push(req.method());
  });
  await page.fill('[name=email]', 'unicode@example.com');
  await page.fill('#password', randomUUID());
  for (const value of [' 𐐀 ', '𐐀'.repeat(49)]) {
    await page.fill('[name=displayName]', value);
    await submit(page, 'accessForm');
    await page.getByText('Enter a name between 2 and 48 characters.').waitFor();
    assert.equal(await page.locator('[name=displayName]').evaluate(el => el === document.activeElement), true);
  }
  assert.deepEqual(requests, []);
  const name = '𐐀'.repeat(48);
  await page.fill('[name=displayName]', name);
  await submit(page, 'accessForm');
  assert.equal(await page.textContent('.username'), name);
  assert.deepEqual(requests, ['POST']);
  console.log('PASS B6  Registration validates code points locally and keeps all 48 letters');
}

async function bookings(mover, other, customer, original, second) {
  const book = ref => customer.click('[href="#bookings/' + ref + '"]');
  const morning = '[value=Morning]';
  const afternoon = '[value=Afternoon]';
  const sent = [];
  customer.on('request', req => {
    if (req.url().endsWith('/booking')) sent.push([new URL(req.url()).pathname, req.postDataJSON()]);
  });
  // The mover controls arrive later. Use the authenticated mover tab for decisions.
  const decide = (number, decisionStatus) => mover.evaluate(([number, decisionStatus]) =>
    api('bookings/' + number + '/decision', { decisionStatus }), [number, decisionStatus]);

  await other.waitForSelector('.status.Requested');
  assert.equal(await other.getByText('Book my move').count(), 0);
  assert.equal(await mover.locator('[href="#bookings"]').count(), 0);
  await other.click('header [href="#bookings"]');
  await other.getByText('No bookings yet').waitFor();
  await customer.getByText('Book my move').waitFor();
  await book(original);
  await customer.waitForSelector('#bookingForm');
  for (const width of [320, 375, 701, 901, 1280]) {
    await customer.setViewportSize({ width, height: 800 });
    assert.equal(await customer.evaluate(() => document.documentElement.scrollWidth <= innerWidth),
      true, 'Booking form overflow at ' + width);
  }
  assert.equal(await customer.innerText('.agreed'), 'R4 000');
  assert.match(await customer.innerText('.trip'), /Durban[\s\S]*Johannesburg/);
  assert.equal(await customer.locator('#bookingForm input:checked').count(), 0);
  await submit(customer, 'bookingForm');
  assert.equal(await customer.locator('dialog[open]').count(), 0);
  console.log('PASS B7  Only accepted customer quotes offer booking and a window is required');

  await customer.check(morning);
  await submit(customer, 'bookingForm');
  await customer.getByRole('button', { name: 'Cancel' }).click();
  assert.equal(await customer.isChecked(morning), true);
  await submit(customer, 'bookingForm');
  await customer.evaluate(ref => {
    location.hash = 'quotes/' + ref;
    document.querySelector('[data-act=sendBooking]').click();
  }, original);
  await customer.waitForSelector('.status.Accepted');
  assert.deepEqual(sent, []);
  console.log('PASS B8  Cancelling or leaving a confirmation sends no request');

  await book(original);
  await customer.check(morning);
  await submit(customer, 'bookingForm');
  await act(customer, 'sendBooking');
  await customer.waitForSelector('.booking-detail .status.Pending');
  await customer.getByText('Awaiting mover confirmation').waitFor();
  const [first] = await customer.evaluate(() => api('bookings'));
  assert.equal(first.quoteId, original);
  assert.equal(customer.url(), origin + '/#bookings/' + first.id);
  assert.deepEqual(sent, [['/api/quotes/' + original.slice(3) + '/booking', { collectionWindow: 'Morning' }]]);
  await customer.reload();
  await customer.waitForSelector('.booking-detail .status.Pending');
  await customer.click('header [href="#bookings"]');
  await customer.waitForSelector('.record .status.Pending');
  assert.equal(await customer.locator('.record').count(), 1);
  await book(first.id);
  await customer.click('[href="#quotes/' + original + '"]');
  await customer.getByText('View booking').waitFor();
  assert.equal(await customer.getByText('Book my move').count(), 0);
  console.log('PASS B9  A morning request has one pending reference across reload, list and quote');

  await act(other, 'reload');
  await other.getByText('No bookings yet').waitFor();
  for (const ref of [first.id, original]) {
    await other.goto(origin + '/#bookings/' + ref);
    await other.getByText('Booking unavailable').waitFor();
    assert.equal(await other.locator('.booking-detail, #bookingForm').count(), 0);
    await other.click('header [href="#bookings"]');
    await other.getByText('No bookings yet').waitFor();
  }
  console.log('PASS B10  Another customer sees neither the booking nor its request form');

  await customer.click('header [href="#quotes"]');
  await openQuote(customer, second);
  await act(customer, 'accept');
  await act(customer, 'yes');
  await book(second);
  await customer.check(morning);
  await submit(customer, 'bookingForm');
  await decide(first.number, 'Confirmed');
  await act(customer, 'sendBooking');
  await customer.getByText('Fully booked').waitFor();
  assert.equal(await customer.isDisabled(morning), true);
  assert.equal(await customer.isEnabled(afternoon), true);
  await customer.locator('#bookingForm .error').filter({ hasText: 'reserved' }).waitFor();
  assert.equal(await customer.evaluate(async () => (await api('bookings')).length), 1);
  console.log('PASS B11  A competing confirmation refreshes the picker and keeps the other window open');

  await customer.setViewportSize({ width: 360, height: 800 });
  const fits = () => customer.evaluate(() => document.documentElement.scrollWidth <= innerWidth);
  assert.equal(await fits(), true);
  await customer.check(afternoon);
  assert.equal(await customer.isVisible('#notice'), false);
  assert.equal(await customer.innerText('#bookingForm .error'), '');
  // The server saves the first POST but its response never reaches the tab.
  await customer.route('**/api/quotes/*/booking', async route => {
    await route.fetch();
    await route.abort();
  }, { times: 1 });
  await submit(customer, 'bookingForm');
  await act(customer, 'sendBooking');
  await customer.getByText(/Could not verify your request/).waitFor();
  await submit(customer, 'bookingForm');
  await act(customer, 'sendBooking');
  await customer.waitForSelector('.booking-detail .status.Pending');
  const all = await customer.evaluate(() => api('bookings'));
  assert.equal(all.length, 2);
  assert.equal(all[0].collectionWindow, 'Afternoon');
  assert.equal(all[0].quoteId, second);
  assert.equal(await fits(), true);
  console.log('PASS B12  A mobile retry after a lost response reopens the same afternoon booking');

  await decide(all[0].number, 'Rejected');
  await act(customer, 'reload');
  await customer.waitForSelector('.booking-detail .status.Rejected');
  await customer.click('[href="#quotes/' + second + '"]');
  await customer.waitForSelector('.status.Accepted');
  await customer.waitForSelector('.status.Rejected');
  assert.equal(await customer.getByText('Book my move').count(), 0);
  await customer.goto(origin + '/#bookings/' + second);
  await customer.waitForSelector('.booking-detail .status.Rejected');
  assert.equal(customer.url(), origin + '/#bookings/' + all[0].id);
  console.log('PASS B13  Rejection preserves the accepted quote and prevents a second request');

  await customer.click('header [href="#bookings"]');
  await customer.waitForSelector('.record .status.Confirmed');
  await customer.waitForSelector('.record .status.Rejected');
  assert.equal(await fits(), true);
  await book(first.id);
  await customer.getByText('Collection confirmed').waitFor();
  assert.match(await customer.innerText('.booking-detail'), /08:00–12:00 SAST/);
  assert.equal(await fits(), true);
  console.log('PASS B14  The customer list and detail show the confirmed slot and final decisions');
}

async function closedWindowsAndNavigation(mover, page) {
  // Price the remaining customer's sample and accept it for the same day.
  const [quote] = await page.evaluate(() => api('quotes'));
  const url = 'quotes/' + quote.number;
  await mover.evaluate(path => api(path + '/offer', { amount: 3800 }), url);
  await page.evaluate(path => api(path + '/decision', { decisionStatus: 'Accepted' }), url);

  // The API tests advance the clock. Here, exercise the all-closed screen
  // without depending on the browser's clock or the time of the test run.
  await page.route('**/api/quotes/*/collection-windows', route =>
    route.fulfill({ json: { morning: 'Closed', afternoon: 'Closed' } }), { times: 1 });
  await page.goto(origin + '/#bookings/' + quote.id);
  await page.getByText(/No windows are available/).waitFor();
  assert.equal(await page.locator('#bookingForm input:disabled').count(), 2);
  assert.equal(await page.locator('#bookingForm [type=submit]').count(), 0);
  await act(page, 'reload');
  await page.getByText('Fully booked').waitFor();
  await page.check('[value=Afternoon]');
  console.log('PASS B15  When both times have passed the picker offers a new move and disables submission');

  const pattern = '**/api/quotes/*/booking';
  const release = await holdNext(page, pattern);
  await submit(page, 'bookingForm');
  await Promise.all([page.waitForRequest(pattern), act(page, 'sendBooking')]);
  assert.equal(await page.locator('#bookingForm').evaluate(form => form.inert), true);
  await page.click('header [href="#quotes"]');
  await page.waitForSelector('.record .status.Accepted');
  const finished = page.waitForResponse(pattern);
  release();
  assert.equal((await finished).status(), 201);
  const [mine] = await page.evaluate(() => api('bookings'));
  assert.equal(mine.quoteId, quote.id);
  assert.equal(page.url(), origin + '/#quotes');
  await openQuote(page, quote.id);
  await page.getByText('View booking').waitFor();
  assert.equal(await page.locator('.panel .status.Pending').count(), 1);
  console.log('PASS B16  A late booking response leaves the current page intact and the request is recoverable');
}

async function run() {
  const browser = await chromium.launch({ executablePath: process.env.COAST_TEST_CHROMIUM });
  try {
    const context = await browser.newContext();
    context.setDefaultTimeout(10000);
    const errors = [];
    context.on('page', page => page.on('pageerror', error => errors.push(error.message)));
    const a = await register(context, 'First Customer', 'register');
    const b = await register(context, 'Second Customer', 'register');
    const desk = await register(context, 'Test Movers', 'mover');
    const ref = await prices(desk.page, a.page, b.page);
    const second = await decisions(desk.page, b.page, ref);
    await logout(desk.page, desk.password, b.page);
    await names(context);
    await bookings(desk.page, a.page, b.page, ref, second);
    await closedWindowsAndNavigation(desk.page, a.page);
    assert.deepEqual(errors, []);
    console.log('16 browser checks passed.');
  } finally {
    await browser.close();
  }
}

run().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
