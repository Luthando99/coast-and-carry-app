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
    await decisions(desk.page, b.page, ref);
    await logout(desk.page, desk.password, b.page);
    await names(context);
    assert.deepEqual(errors, []);
    console.log('6 browser checks passed.');
  } finally {
    await browser.close();
  }
}

run().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
