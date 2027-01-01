'use strict';
const $ = (s) => document.querySelector(s);
const icon = (name) =>
  '<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round">' +
  ICONS[name] +
  '</svg>';
const escapeHTML = (s) =>
  String(s ?? '').replace(
    /[&<>"']/g,
    (k) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[k],
  );
const e = escapeHTML;
const itemCount = (d) => MOVES.count(d) + ' item' + (MOVES.count(d) === 1 ? '' : 's');
const rand = (n) => 'R' + String(n).replace(/\B(?=(\d{3})+(?!\d))/g, ' ');
const fmt = (d) =>
  d
    ? new Date(d + 'T12:00:00Z').toLocaleDateString('en-GB', {
        day: 'numeric',
        month: 'short',
        year: 'numeric',
        timeZone: 'Africa/Johannesburg',
      })
    : 'Not set';

let step = 0,
  search = '',
  filter = '',
  view = '',
  data,
  notice,
  person = null,
  busy = false,
  loadId = 0;
const sessionKey = 'cc-m2-session';
let sessionId = '', expiryTimer;
try {
  sessionId = sessionStorage.getItem(sessionKey) || '';
} catch {}
function clearDraft() {
  data.draft = MOVES.fresh();
  data.stage = 0;
  data.key = crypto.randomUUID();
}
function getDraft() {
  return data.draft;
}
function changed() {
  data.key = crypto.randomUUID();
}
function selectSession(value) {
  sessionId = value;
  try {
    if (sessionId) sessionStorage.setItem(sessionKey, sessionId);
    else sessionStorage.removeItem(sessionKey);
  } catch {}
}
async function api(url, body, { session = sessionId, keepalive = false } = {}) {
  let result;
  try {
    const headers = { 'X-Coast-Client': 'web' };
    if (session) headers['X-Coast-Session'] = session;
    if (body) headers['Content-Type'] = 'application/json';
    result = await fetch('/api/' + url, {
      headers,
      method: body ? 'POST' : 'GET',
      body: body ? JSON.stringify(body) : undefined,
      cache: 'no-store',
      keepalive,
    });
  } catch {
    throw new Error('The local API is offline. Check the terminal and try again.');
  }
  const value = await result.json().catch(() => null);
  if (!result.ok) {
    const problem = new Error(result.status === 429 ? 'Too many attempts. Wait a minute and try again.' :
      value?.title || 'Check the details and try again.');
    problem.status = result.status;
    throw problem;
  }
  if (!value) throw new Error('The server returned an unexpected response.');
  return value;
}
function startScreen(message = '', mode = 'login') {
  ++loadId;
  if ($('#dialog').open) $('#dialog').close();
  $('#dialog').replaceChildren();
  delete $('#dialog').dataset.quote;
  clearTimeout(expiryTimer);
  $('#notice').hidden = true;
  $('#notice').textContent = '';
  $('#main').inert = false;
  selectSession('');
  person = null;
  view = '';
  search = '';
  filter = '';
  data = { list: [] };
  clearDraft();
  const signup = mode !== 'login';
  const mover = mode === 'mover';
  const heading = mover ? 'Set up the mover desk' : signup ? 'Create your account' : 'Welcome back';
  const lead = mover ? 'Use your invitation to register the first mover.' :
    signup ? 'Request a move and keep all your quotes together.' :
    'Sign in to plan a move or manage quotes.';
  const title = signup ? mover ? 'Create mover account' : 'Create customer account' : 'Sign in';
  document.title = title + ' | Coast & Carry';
  $('#header').innerHTML =
    '<div class="wide flex entry-head">' + logo + '<span class="badge">Local demo</span></div>';
  $('#main').innerHTML = `
    <section class="arrival">
      <div class="wide arrival-grid">
        <div class="arrival-art" aria-hidden="true">
          <p>Moving made <em>simple.</em></p>
        </div>
        <form id="accessForm" method="post" data-mode="${mode}" class="panel login">
          <h1>${heading}</h1>
          <p class="muted">${lead}</p>
          ${signup ? `<label class="field"><span>${icon('UserRound')} Name</span>
            <input name="displayName" autocomplete="name" placeholder="Your name" required></label>` : ''}
          <label class="field"><span>${icon('Mail')} Email address</span>
            <input name="email" type="email" autocomplete="username" placeholder="you@example.com" maxlength="254" required></label>
          <div class="field">
            <label for="password">${lockIcon} Password</label>
            <div class="secret">
              <input id="password" name="password" type="password" autocomplete="${signup ? 'new-password' : 'current-password'}"
                required minlength="${signup ? '12' : '1'}" maxlength="128" placeholder="${signup ? 'At least 12 characters' : 'Enter your password'}">
              <button type="button" class="text" data-act="reveal" aria-controls="password" aria-pressed="false">Show</button>
            </div>
          </div>
          ${mover ? `<label class="field"><span>${icon('ShieldCheck')} Mover invitation</span>
            <input name="invitation" type="password" autocomplete="off" required maxlength="64" placeholder="Paste the one-time invitation">
            <small>Find it in the terminal when you first run the app.</small></label>` : ''}
          ${signup ? '<p class="small sample-note">Use a fictional email and a unique demo password.</p>' : ''}
          <div class="error" role="alert">${e(message)}</div>
          <button class="btn" type="submit">${title} ${icon('MoveRight')}</button>
          ${signup ? '<p class="join">Already registered? ' + btn('login', 'Sign in', 'text') + '</p>' :
            '<p class="join">New to Coast &amp; Carry? ' + btn('register', 'Create an account', 'text') + '</p>' +
            '<div class="invitation" hidden>' + btn('mover', 'I have a mover invitation', 'text', 'Truck') + '</div>'}
        </form>
      </div>
    </section>`;
  if (!signup) {
    const invitation = $('.invitation');
    api('auth/setup').then(({ needsMover }) => {
      invitation.hidden = !needsMover;
    }).catch(() => {}); // Keep the form available during temporary connection errors.
  }
}
const lockIcon = '<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.85"><rect x="4" y="10" width="16" height="11" rx="2"/><path d="M7 10V7a5 5 0 0 1 10 0v3M12 14v3"/></svg>';
async function signIn(form) {
  if (busy) return;
  busy = true;
  try {
    if (form) {
      const values = Object.fromEntries(new FormData(form));
      if (values.displayName !== undefined) {
        // HTML length attributes count UTF-16 units. The database counts code points.
        values.displayName = values.displayName.replace(/^\p{White_Space}+|\p{White_Space}+$/gu, '');
        const length = [...values.displayName].length;
        if (length < 2 || length > 48 || /\p{Cc}/u.test(values.displayName)) {
          showError('Enter a name between 2 and 48 characters.');
          form.elements.displayName.focus();
          return;
        }
      }
      form.inert = true;
      const action = form.dataset.mode === 'login' ? 'login' : 'register';
      const result = await api('auth/' + action, values);
      person = result.user;
      selectSession(result.session);
      history.replaceState(null, '', person.isMover ? '#desk' : '#plan');
    } else {
      person = await api('me');
    }
    // The server also enforces expiry when a background tab throttles timers.
    const remaining = Math.max(0, Date.parse(person.expires) - Date.now());
    expiryTimer = setTimeout(() => startScreen('Your session expired. Please sign in again.'), remaining);
    data = { list: [] };
    clearDraft();
    await render();
  } catch (err) {
    if (!form) return startScreen(err.message);
    form.inert = false;
    showError(err.message);
    form.elements.password.focus();
  } finally {
    busy = false;
  }
}
async function signOut() {
  // Forget the session synchronously, even if the tab reloads during revocation.
  const session = sessionId;
  startScreen();
  history.replaceState(null, '', '/');
  $('#main').focus();
  const error = $('#accessForm .error');
  try {
    await api('auth/logout', {}, { session, keepalive: true });
  } catch (err) {
    // A late response must never reset a newer sign-in or replace its feedback.
    if (err.status !== 401 && error.isConnected && !error.textContent && !busy)
      error.textContent = 'This tab is signed out. Server logout could not be confirmed. Restart the local app to end all sessions.';
  }
}
const logo =
  '<a class="brand" href="#plan" aria-label="Coast and Carry homepage"><img src="assets/logo.svg" alt=""><span>Coast <em>&amp;</em> Carry</span></a>';
function toast(message) {
  clearTimeout(notice);
  $('#notice').hidden = false;
  $('#notice').textContent = message;
  notice = setTimeout(() => ($('#notice').hidden = true), 3500);
}
function go(url) {
  if (location.hash === '#' + url) render();
  else location.hash = url;
}
function tag(which) {
  return '<span class="status ' + which + '">' + which + '</span>';
}
function btn(action, txt, cl = 'btn', ico = '') {
  return (
    '<button type="button" data-act="' +
    action +
    '" class="' +
    cl +
    '">' +
    (ico ? icon(ico) : '') +
    txt +
    '</button>'
  );
}
function nav(url, txt, cl = 'btn', ico = '') {
  return '<a href="#' + url + '" class="' + cl + '">' + (ico ? icon(ico) : '') + txt + '</a>';
}
const help = (t) => '<div class="info">' + icon('Info') + '<p>' + t + '</p></div>';
function header() {
  const pending = data.list.filter((r) => r.status === 'Requested').length;
  const tab = (url, text, ico, n = 0) =>
    '<a class="tab ' +
    (view === url ? 'active" aria-current="page"' : '"') +
    ' href="#' +
    url +
    '">' +
    icon(ico) +
    text +
    (n ? '<span class="pill">' + n + '</span>' : '') +
    '</a>';

  const tabs = person.isMover
    ? tab('desk', 'Mover desk', 'LayoutDashboard', pending)
    : tab('plan', 'Plan a move', 'Truck') +
      tab('quotes', 'My quotes', 'FileText', data.list.filter((x) => x.status === 'Quoted').length) +
      tab('bookings', 'My bookings', 'CalendarCheck2');
  $('#header').innerHTML =
    '<div class="wide flex">' +
    logo +
    '<nav aria-label="Main">' +
    tabs +
    '</nav>' +
    btn('account', '<span class="username">' + e(person.displayName) + '</span>', 'badge', 'UserRound') +
    '</div>';
}
function select(name, label, items, placeholder, ico, cls = '') {
  return (
    '<label class="field ' +
    cls +
    '"><span>' +
    icon(ico) +
    label +
    '</span><select name="' +
    name +
    '" required><option value="">' +
    placeholder +
    '</option>' +
    items
      .map((v) => '<option ' + (getDraft()[name] === v ? 'selected' : '') + '>' + v + '</option>')
      .join('') +
    '</select></label>'
  );
}
function input(name, label, placeholder, ico, options = '', cls = '') {
  return (
    '<label class="field ' +
    cls +
    '"><span>' +
    icon(ico) +
    label +
    '</span><input required name="' +
    name +
    '" value="' +
    e(getDraft()[name]) +
    '" placeholder="' +
    placeholder +
    '" ' +
    options +
    '></label>'
  );
}
const stages = [
  ['Route', 'Your route', 'MapPin'],
  ['Inventory', 'Inventory', 'Package'],
  ['Contact', 'Contact details', 'UserRound'],
  ['Review', 'Review', 'ClipboardCheck'],
];
function steps() {
  return (
    '<nav class="steps" aria-label="Quote steps">' +
    stages
      .map(
        ([sm, txt, ico], i) =>
          (i ? '<span class="' + (i <= step ? 'past' : '') + '"></span>' : '') +
          '<button type="button" class="step ' +
          (i < step ? 'past' : i === step ? 'here' : '') +
          '" ' +
          (step === i ? 'aria-current="step"' : '') +
          ' data-act="step' +
          i +
          '" ' +
          (i >= step ? 'disabled' : '') +
          '><i>' +
          icon(i < step ? 'Check' : ico) +
          '</i><b class="short">' +
          sm +
          '</b><b class="long">' +
          txt +
          '</b></button>',
      )
      .join('') +
    '</nav>'
  );
}
function route(d) {
  const place = (city, sub, access, placeholder) =>
    '<div><small>' +
    placeholder +
    '</small><strong class="' +
    (!city && !sub ? 'unset' : '') +
    '">' +
    (e([sub, city].filter(Boolean).join(', ')) || 'Choose a city') +
    '</strong>' +
    (access ? '<span>' + e(access) + '</span>' : '') +
    '</div>';
  return (
    '<div class="route">' +
    place(d.from, d.pickup, d.stairs, 'Moving from') +
    place(d.to, d.dropoff, d.endAccess, 'Moving to') +
    '</div>'
  );
}
function inventory(d) {
  return (
    '<ul class="sumList">' +
    MOVES.items
      .filter(([id]) => d.qty[id])
      .map(([id, name]) => '<li><span>' + name + '</span><b>× ' + d.qty[id] + '</b></li>')
      .join('') +
    MOVES.extra
      .filter(([id]) => d.extras.includes(id))
      .map(([, name]) => '<li>' + name + '</li>')
      .join('') +
    '</ul>'
  );
}
function contact(d) {
  return '<p class="note"><b>' + e(d.name) + '</b><br>' + e(d.email) + '<br>' + e(d.phone) + '</p>';
}
function facts(rows) {
  return (
    '<dl class="data">' +
    rows
      .map(
        ([title, value, ico]) => '<dt>' + (ico ? icon(ico) : '') + title + '</dt><dd>' + value + '</dd>',
      )
      .join('') +
    '</dl>'
  );
}
function summary(d) {
  return (
    '<h2 class="head">' +
    icon('ClipboardList') +
    'Move summary</h2>' +
    route(d) +
    '<div class="line">' +
    facts([
      ['Moving date', fmt(d.date), 'CalendarDays'],
      ['Inventory', itemCount(d), 'Package'],
    ]) +
    '</div>' +
    (MOVES.count(d) ? '<div class="line">' + inventory(d) + '</div>' : '') +
    (step === 3
      ? ''
      : help('Use sample details. Submitted quotes are saved in your local PostgreSQL database.')) +
    (step === 0
      ? '<div class="line">' + btn('how', 'How quotes work', 'text', 'CircleHelp') + '</div>'
      : '')
  );
}
function routeForm() {
  return (
    '<div class="title split"><h2>Where are you moving?</h2>' +
    btn('sample', 'Try a sample move', 'text', 'WandSparkles') +
    '</div>' +
    '<div class="fields">' +
    select('from', 'Moving from', MOVES.cities, 'Select city', 'MapPin') +
    select('to', 'Moving to', MOVES.cities, 'Select city', 'MapPinCheck', 'destination') +
    '<button class="swap" type="button" title="Swap collection and delivery" aria-label="Swap collection and delivery" data-act="swap">' +
    icon('ArrowLeftRight') +
    '</button>' +
    input('pickup', 'Collection suburb', 'e.g. Berea', 'Home', 'maxlength="70"', 'pickup') +
    input('dropoff', 'Delivery suburb', 'e.g. Melville', 'Home', 'maxlength="70"', 'destination2') +
    select('stairs', 'Collection access', MOVES.access, 'Select access', 'Building2', 'access1') +
    select('endAccess', 'Delivery access', MOVES.access, 'Select access', 'Building2', 'access2') +
    input(
      'date',
      'Moving date',
      '',
      'CalendarDays',
      'type="date" min="' + MOVES.today() + '" max="' + MOVES.today(365) + '"',
      'date col',
    ) +
    '</div>'
  );
}
function tile(d, id, name, ico) {
  const n = d.qty[id] || 0;
  const control = (plus) =>
    '<button type="button" data-act="' +
    (plus ? 'add-' : 'sub-') +
    id +
    '" ' +
    (plus ? (n >= 99 ? 'disabled' : '') : !n ? 'disabled' : '') +
    ' aria-label="' +
    (plus ? 'Add ' : 'Remove ') +
    name.toLowerCase() +
    '">' +
    icon(plus ? 'Plus' : 'Minus') +
    '</button>';
  return (
    '<div class="tile ' +
    (n ? 'selected' : '') +
    '" id="tile-' +
    id +
    '"><span class="flex">' +
    icon(ico) +
    name +
    '</span><div class="count">' +
    control(false) +
    '<output aria-label="' +
    name +
    ' quantity">' +
    n +
    '</output>' +
    control(true) +
    '</div></div>'
  );
}
function itemsForm(d) {
  return (
    '<div class="title"><h2>What’s coming with you?</h2><p class="desc">Add each item you want the movers to take.</p></div><div class="tiles">' +
    MOVES.items.map((item) => tile(d, ...item)).join('') +
    '</div>' +
    '<h3 class="space">Extra services</h3><div class="checks">' +
    MOVES.extra
      .map(
        ([id, name]) =>
          '<label class="check"><input type="checkbox" value="' +
          id +
          '" name="extras" ' +
          (d.extras.includes(id) ? 'checked' : '') +
          '>' +
          name +
          '</label>',
      )
      .join('') +
    '</div>' +
    '<label class="field space"><span>Moving notes</span><textarea name="notes" rows="3" maxlength="500" placeholder="Tell us about bulky items, tight corners or other items you added.">' +
    e(d.notes) +
    '</textarea></label>'
  );
}
function contactForm() {
  return (
    '<div class="title"><h2>Who’s moving?</h2><p class="desc">Use fictional contact details to try the quote process.</p></div>' +
    '<div class="fields">' +
    input('name', 'Full name', 'Sam Demo', 'UserRound', 'minlength="2" maxlength="80"', 'col') +
    input('phone', 'Mobile number', '000 000 0000', 'Phone', 'type="tel" maxlength="20"') +
    input('email', 'Email address', 'sam@example.com', 'Mail', 'type="email" maxlength="120"') +
    '</div>' +
    '<div class="space">' +
    btn('mock', 'Fill in demo contact', 'text', 'ContactRound') +
    '</div>' +
    help('Your quote will appear in My quotes. No email or SMS will be sent.')
  );
}
function reviewForm(d) {
  const edit = (k, label) =>
    '<div class="split"><h3>' + label + '</h3>' + btn('step' + k, 'Edit', 'text', 'Pencil') + '</div>';
  return (
    '<div class="title"><h2>Check your move</h2><p class="desc">Make sure the route, inventory and contact details look right.</p></div><div class="review">' +
    edit(0, 'Route and access') +
    route(d) +
    '<p class="space"><b>Moving date</b> &nbsp; ' +
    fmt(d.date) +
    '</p><div class="line">' +
    edit(1, 'Inventory and extras') +
    '<div style="margin-top:12px">' +
    inventory(d) +
    '</div>' +
    (d.notes ? '<p class="note">' + e(d.notes) + '</p>' : '') +
    '</div><div class="line">' +
    edit(2, 'Contact details') +
    contact(d) +
    '</div></div>' +
    help('The mover will see these details in the local database. No booking or payment will be made.')
  );
}
function wizard(scroll = false) {
  const d = getDraft();
  $('.workspace').innerHTML =
    steps() +
    '<div class="layout"><form class="panel" id="moveForm" autocomplete="off">' +
    [routeForm, itemsForm, contactForm, reviewForm][step](d) +
    '<div role="alert" class="error"></div><div class="actions">' +
    (step ? btn('back', 'Back', 'btn secondary') : btn('clear', 'Clear form', 'text')) +
    '<button type="submit" class="btn">' +
    ['Continue to inventory', 'Continue to contact', 'Review request', 'Request quote'][step] +
    '</button></div></form><aside class="panel summary" id="summary">' +
    summary(d) +
    '</aside></div>';
  if (scroll) {
    $('.workspace').scrollIntoView({ block: 'start' });
    $('#moveForm h2').tabIndex = -1;
    $('#moveForm h2').focus({ preventScroll: true });
  }
}
function home() {
  step = data.stage || 0;
  $('#main').innerHTML =
    '<div class="hero"><div class="art" aria-hidden="true"></div><div class="wide"><h1>Moving made<span>simple.</span></h1><p>Moving in or between Durban, Johannesburg and Cape Town? Request a quote in four steps.</p></div></div><section class="workspace wide" aria-label="Plan a move"></section>';
  wizard(step > 0);
}
function editStep(i) {
  data.stage = step = i;
  wizard(true);
}
function showError(t) {
  const el = $('.error');
  el.textContent = t;
  el.scrollIntoView({ block: 'nearest' });
}
async function submitRequest() {
  const d = getDraft();
  if (!MOVES.validStep(d, step) && step < 3) {
    showError(
      [
        'Enter two different suburbs or cities and check your moving date.',
        'Select at least one item. If you selected “Other item”, describe it in the notes.',
        'Enter a name, valid email and a 10-digit South African number or +27 equivalent.',
      ][step],
    );
    return;
  }
  if (step < 3) {
    editStep(step + 1);
    return;
  }
  for (let k = 0; k < 3; k++)
    if (!MOVES.validStep(d, k)) {
      editStep(k);
      showError('Check these details before requesting your quote.');
      return;
    }

  await save('quotes', { requestId: data.key, move: d }, (q) => {
    clearDraft();
    go('sent/' + q.id);
  });
}
function sent(r) {
  if (!r) return missing();
  $('#main').innerHTML =
    '<section class="success panel wide"><span class="circle">' +
    icon('CircleCheck') +
    '</span><span class="eyebrow">' +
    r.id +
    '</span><h1>Quote requested</h1><p>' +
    e(r.d.from) +
    ' to ' +
    e(r.d.to) +
    ' · ' +
    fmt(r.d.date) +
    ' · ' +
    itemCount(r.d) +
    '</p><p class="muted">Your request is saved in PostgreSQL. Open a new tab and sign in with your mover account to prepare an offer. After making an offer, return here and select View my request.</p><a href="/" target="_blank" rel="noopener noreferrer" class="btn">Open mover tab</a>' +
    nav('quotes/' + r.id, 'View my request', 'btn secondary') +
    '</section>';
}
function missing() {
  $('#main').innerHTML =
    '<div class="wide page"><div class="panel empty"><h2>Request unavailable</h2><p>Check your reference and the workspace you opened.</p>' +
    nav('plan', 'Plan a move') +
    '</div></div>';
}
function indexPage() {
  const desk = view === 'desk';
  $('#main').innerHTML =
    '<section class="wide page"><div class="intro split"><div><h1>' +
    (desk ? 'Mover desk' : 'My quotes') +
    '</h1><p class="muted">' +
    (desk
      ? 'Review requests and prepare sample prices in rand.'
      : 'Track your requests and respond to prices from the mover.') +
    '</p></div>' +
    (desk
      ? btn('reload', 'Refresh requests', 'btn', 'RotateCcw')
      : nav('plan', 'Plan a move', 'btn', 'Plus')) +
    '</div>' +
    '<div class="filters"><label class="field grow"><span>' +
    icon('Search') +
    'Search</span><input type="search" id="search" placeholder="Reference, name or city"></label><label class="field"><span>Status</span><select id="filter"><option value="">All statuses</option>' +
    MOVES.labels.map((x) => '<option>' + x + '</option>').join('') +
    '</select></label></div><div id="results"></div><div class="split wrap line"><p class="small">Saved in local PostgreSQL.</p>' +
    btn('reload', 'Refresh', 'text', 'RotateCcw') +
    '</div></section>';
  $('#search').value = search;
  $('#filter').value = filter;
  results();
}
function results() {
  const matches = data.list.filter(
    ({ d, id, status }) =>
      (!filter || status === filter) &&
      [id, d.name, d.from, d.to, d.pickup, d.dropoff]
        .join(' ')
        .toLowerCase()
        .includes(search.toLowerCase().trim()),
  );
  $('#results').innerHTML = matches.length
    ? '<ul class="list">' +
      matches
        .map(
          ({ id, d, status, offer }) =>
            '<li><a class="record" href="#' +
            view +
            '/' +
            id +
            '"><span class="ref">' +
            id +
            '</span><div class="places"><strong>' +
            e(d.from) +
            ' to ' +
            e(d.to) +
            '</strong><small>' +
            fmt(d.date) +
            ' · ' +
            itemCount(d) +
            '</small></div><div class="customer"><strong>' +
            e(d.name) +
            '</strong><small>' +
            (offer ? rand(offer.amount) : 'Awaiting price') +
            '</small></div>' +
            tag(status) +
            icon('ChevronRight') +
            '</a></li>',
        )
        .join('') +
      '</ul>'
    : '<div class="panel empty space"><span class="circle">' +
      icon('ClipboardList') +
      '</span>' +
      (data.list.length
        ? '<h2>No matching quotes</h2>' + btn('unfilter', 'Clear search and filters', 'text')
        : '<h2>No requests yet</h2>' +
          (view === 'desk'
            ? '<p class="muted">Request a quote from a customer account in another tab, then refresh this list.</p>'
            : btn('sample', 'Try a sample move', 'btn', 'WandSparkles'))) +
      '</div>';
}
function pricing(r) {
  const q = r.estimate;
  return (
    '<form id="priceForm" data-quote="' + e(r.id) + '" class="panel stack"><h2>Prepare a quote</h2><p class="small">Illustrative rates for this demo. Adjust the total to reflect the move.</p>' +
    facts([
      ['Route', rand(q.route)],
      ['Inventory', rand(q.load)],
      ['Stairs', rand(q.stairs)],
      ['Extra services', rand(q.add)],
    ]) +
    '<div class="split"><strong>Suggested total</strong><strong>' +
    rand(q.total) +
    '</strong></div>' +
    '<label class="field"><span>Quote total (R)</span><input type="number" name="amount" value="' +
    q.total +
    '" min="1" max="999999" step="1" required></label>' +
    '<label class="field"><span>Note to customer <em>(optional)</em></span><textarea name="comment" maxlength="400" placeholder="What does the price cover?"></textarea></label>' +
    '<p class="small">The customer will see the price after refreshing. No message leaves the demo.</p><div class="error" role="alert"></div>' +
    '<button type="submit" class="btn">' +
    icon('Send') +
    'Offer price</button></form>'
  );
}
function response(r, booking) {
  const desk = view === 'desk',
    open = r.status === 'Quoted';
  return (
    '<aside class="panel"><h2>' +
    (r.offer ? 'Moving quote' : 'Request received') +
    '</h2>' +
    (r.offer
      ? '<div class="price"><span class="small">Demo price</span><p class="money">' +
        rand(r.offer.amount) +
        '</p>' +
        (r.offer.comment ? '<p class="note">' + e(r.offer.comment) + '</p>' : '') +
        '</div>'
      : '<p class="desc">Waiting for a price. Refresh after the mover makes an offer.</p>') +
    (open && !desk
      ? '<div class="stack">' +
        btn('accept', 'Accept quote', 'btn', 'Check') +
        btn('decline', 'Decline quote', 'btn secondary') +
        '</div>'
      : open
        ? '<p>The customer can now review this quote.</p>'
        : r.offer
          ? r.status === 'Accepted' && !desk
            ? bookingAction(r, booking)
            : '<p>Quote ' + r.status.toLowerCase() + '. No payment was taken.</p>'
          : '') +
    '<div class="line stack noPrint">' +
    btn('reload', 'Refresh status', 'btn secondary', 'RotateCcw') +
    (r.offer ? btn('print', 'Print quote', 'text', 'Printer') : '') +
    '</div></aside>'
  );
}
function detail(r, booking) {
  if (!r) return missing();
  data.detail = r;
  const d = r.d,
    desk = view === 'desk';
  $('#main').innerHTML =
    '<section class="wide page"><div class="split">' +
    nav(view, desk ? 'All mover requests' : 'All my quotes', 'text', 'ClipboardList') +
    tag(r.status) +
    '</div>' +
    '<div class="work"><h1>' +
    e(d.from) +
    ' to ' +
    e(d.to) +
    '</h1><p class="desc">' +
    r.id +
    ' · Requested ' +
    fmt(r.created) +
    '</p></div><div class="layout work">' +
    '<article class="panel"><div class="split wrap"><h2>Move details</h2><strong class="flex">' +
    icon('CalendarDays') +
    fmt(d.date) +
    '</strong></div>' +
    route(d) +
    '<div class="line stack"><div class="split"><h3>Inventory and extras</h3><b>' +
    itemCount(d) +
    '</b></div>' +
    inventory(d) +
    '</div>' +
    (d.notes
      ? '<div class="line"><h3>Moving notes</h3><p class="note">' + e(d.notes) + '</p></div>'
      : '') +
    '<div class="line"><h3>Customer</h3>' +
    contact(d) +
    '</div>' +
    (desk
      ? ''
      : '<div class="line split wrap noPrint">' +
        btn('reuse', 'Copy to new request', 'text', 'Copy') +
        '</div>') +
    '</article>' +
    (desk && r.status === 'Requested' ? pricing(r) : response(r, booking)) +
    '</div></section>';
}
function displayedQuote() {
  // The URL can change before hashchange runs. Never select an action target from it.
  const r = data.detail;
  return r && location.hash === '#' + view + '/' + r.id ? r : null;
}

async function save(endpoint, body, onSuccess) {
  if (busy) return;
  const original = sessionId;
  busy = true;
  const form = $('#moveForm') || $('#priceForm');
  if (form) form.inert = true;
  try {
    const q = await api(endpoint, body);
    if (original === sessionId) await onSuccess(q);
  } catch (err) {
    if (sessionId !== original) return;
    if (err.status === 401) return startScreen(err.message);
    if (err.status === 409 || err.status === 404) await render();
    if ($('.error')) showError(err.message);
    else toast(err.message);
  } finally {
    busy = false;
    if (form) form.inert = false;
  }
}
function transition(quoteId, next, offer) {
  const r = displayedQuote();
  if (!r || r.id !== quoteId) return;
  const quoting = next === 'Quoted';
  return save(
    'quotes/' + r.number + (quoting ? '/offer' : '/decision'),
    quoting ? offer : { decisionStatus: next },
    async () => {
      await render();
      toast(
        quoting ? 'Price offered. The customer can now review it.' : 'Quote ' + next.toLowerCase() + '.',
      );
    },
  );
}
async function render() {
  if (!person) return;
  const generation = ++loadId;
  clearTimeout(notice);
  $('#notice').hidden = true;
  if ($('#dialog').open) $('#dialog').close();
  data.detail = null;
  const main = $('#main');
  main.inert = true;
  const route = location.hash;
  const [where, id] = route.slice(1).split('/');
  const last = view;
  view = person.isMover ? 'desk' : ['quotes', 'sent', 'bookings'].includes(where) ? where : 'plan';
  const target = view === where && route === '#' + where + '/' + id ? id : undefined;
  if (last !== view) {
    filter = '';
    search = '';
  }
  let quote, bookings = [], windows;
  const current = () => generation === loadId && route === location.hash;
  try {
    const quotes = await api('quotes');
    if (!current()) return;
    data.list = quotes.map((r) => ({
      ...r,
      d: r.move,
      created: new Date(Date.parse(r.createdAt) + 7200000).toISOString().slice(0, 10),
    }));
    quote = data.list.find((r) => r.id === target);
    if (view === 'bookings' || (view === 'quotes' && quote?.status === 'Accepted')) {
      bookings = await api('bookings');
      if (!current()) return;
      if (view === 'bookings' && quote?.status === 'Accepted' && !bookings.some(b => b.quoteId === target)) {
        windows = await api('quotes/' + quote.number + '/collection-windows');
        if (!current()) return;
      }
    }
  } catch (err) {
    if (!current()) return;
    if (err.status === 401) return startScreen(err.message);
    header();
    main.inert = false;
    main.innerHTML =
      '<div class="wide page"><section class="panel stack"><h2>Could not load this page</h2><p>' +
      e(err.message) +
      '</p>' +
      btn('reload', 'Retry') +
      '</section></div>';
    return;
  }
  header();
  window.scrollTo(0, 0);
  main.inert = false;
  if (view === 'plan') home();
  else if (view === 'sent') sent(quote);
  else if (view === 'bookings') bookingPage(target, quote, bookings, windows);
  else if (target) detail(quote, bookings.find(b => b.quoteId === target));
  else indexPage();
  document.title =
    { plan: 'Plan a move', desk: 'Mover desk', quotes: 'My quotes', bookings: 'My bookings', sent: 'Quote requested' }[view] +
    ' | Coast & Carry';
  $('#main').focus({ preventScroll: true });
}
function modal(title, html, action = 'close', caption = 'Got it', destructive = false, quoteId = '') {
  const dialog = $('#dialog');
  dialog.dataset.quote = quoteId;
  dialog.innerHTML =
    '<div class="split"><h2 id="dialogTitle">' +
    title +
    '</h2><button class="square" data-act="close" aria-label="Close">' +
    icon('X') +
    '</button></div>' +
    html +
    '<div class="split">' +
    (action === 'close' ? '' : btn('close', 'Cancel', 'btn secondary')) +
    btn(action, caption, 'btn' + (destructive ? ' secondary danger' : '')) +
    '</div>';
  dialog.showModal();
}
function replaceWith(d, start = 0) {
  data.draft = d;
  data.stage = start;
  changed();
  if (view === 'plan') {
    editStep(start);
  } else go('plan');
}
function alreadyStarted() {
  return JSON.stringify(getDraft()) !== JSON.stringify(MOVES.fresh());
}
function confirmReplacement(action) {
  if (alreadyStarted())
    modal(
      'Replace your draft?',
      '<p class="desc">This replaces the move you are currently planning. Submitted requests stay in My quotes.</p>',
      action,
      'Replace draft',
    );
  else act(action);
}
function act(action) {
  if (busy) return;
  if (['yes', 'no', 'sendBooking'].includes(action) && !$('#dialog').open) return;
  if (action !== 'close' && $('#dialog').open) $('#dialog').close();
  const d = getDraft();
  const r = displayedQuote();
  if (/^step[0-3]$/.test(action)) return editStep(Number(action.slice(-1)));
  if (/^(add|sub)-/.test(action)) {
    const [op, key] = action.split('-'),
      n = (d.qty[key] || 0) + (op === 'add' ? 1 : -1);
    if (n > 0) d.qty[key] = Math.min(99, n);
    else delete d.qty[key];
    const tileNode = $('#tile-' + key);
    tileNode.outerHTML = tile(d, ...MOVES.items.find((x) => x[0] === key));
    const btns = $('#tile-' + key).querySelectorAll('button');
    const which = op === 'add' ? 1 : 0;
    (btns[which].disabled ? btns[1 - which] : btns[which]).focus({ preventScroll: true });
    return updated();
  }
  switch (action) {
    case 'register':
    case 'login':
    case 'mover':
      startScreen('', action);
      $('#accessForm input').focus({preventScroll: true});
      return;
    case 'reveal': {
      const field = $('#password');
      const hidden = field.type === 'password';
      field.type = hidden ? 'text' : 'password';
      const toggle = $('[data-act="reveal"]');
      toggle.textContent = hidden ? 'Hide' : 'Show';
      toggle.setAttribute('aria-pressed', String(hidden));
      return;
    }
    case 'account':
      return modal(
        person.isMover ? 'Mover account' : 'Customer account',
        '<p class="account-info"><strong>' + e(person.displayName) + '</strong><br>' + e(person.email) +
        '</p><p class="desc">Signing out clears your draft. Your saved quotes and bookings stay in your account.</p><a class="text space" href="/" target="_blank" rel="noopener noreferrer">Open another tab</a>',
        'logout',
        'Sign out',
      );
    case 'logout':
      return signOut();
    case 'sendBooking':
      return sendBooking($('#dialog').dataset);
    case 'reload':
      return render();
    case 'how':
      return modal(
        'How quotes work',
        '<p class="desc">Submit your route and inventory. In a separate tab, sign in as the mover to open the request and offer a price. Return to My quotes and refresh to accept or decline it.</p>',
      );
    case 'about':
      return modal(
        'About this demo',
        '<p class="desc">Coast &amp; Carry is a fictional business. This local project by Luthando Mtolo uses C#, ASP.NET Core and PostgreSQL. Use sample details only.</p><p class="desc">Prices are illustrative. Requests and decisions stay in your development database after you sign out. Collection requests are simulated. Only the mover can confirm a booking. No emails or payments are sent.</p>',
      );
    case 'close':
      return $('#dialog').close();
    case 'sample':
      return confirmReplacement('insert');
    case 'insert':
      replaceWith(MOVES.sample());
      return toast('Sample loaded. Review the route, then continue to inventory.');
    case 'back':
      return editStep(step - 1);
    case 'swap':
      for (const [a, b] of [
        ['from', 'to'],
        ['pickup', 'dropoff'],
        ['stairs', 'endAccess'],
      ])
        [d[a], d[b]] = [d[b], d[a]];
      changed();
      return wizard();
    case 'clear':
      if (alreadyStarted())
        return modal(
          'Clear this form?',
          '<p class="desc">This removes all details from your current draft.</p>',
          'doClear',
          'Clear form',
          true,
        );
      return;
    case 'doClear':
      clearDraft();
      return wizard();
    case 'mock':
      for (const k of ['name', 'email', 'phone']) d[k] = MOVES.sample()[k];
      changed();
      return wizard();
    case 'unfilter':
      filter = search = '';
      return indexPage();
    case 'accept':
    case 'decline':
      if (r?.status === 'Quoted')
        return modal(
          action === 'accept' ? 'Accept this quote?' : 'Decline this quote?',
          '<p class="desc">' +
            r.id +
            ' · ' +
            rand(r.offer.amount) +
            '</p><p class="desc">This decision is final for this sample. It won’t book a move or charge you.</p>',
          action === 'accept' ? 'yes' : 'no',
          action === 'accept' ? 'Accept quote' : 'Decline quote',
          action === 'decline',
          r.id,
        );
      return;
    case 'yes':
    case 'no':
      return transition($('#dialog').dataset.quote, action === 'yes' ? 'Accepted' : 'Declined');
    case 'reuse':
      return confirmReplacement('doReuse');
    case 'doReuse':
      if (!r) return;
      return replaceWith({
        ...structuredCloneSafe(r.d),
        date: r.d.date >= MOVES.today() ? r.d.date : '',
      });
    case 'print':
      return window.print();
  }
}
const structuredCloneSafe = (obj) => JSON.parse(JSON.stringify(obj));
function updated() {
  if ($('.error')) $('.error').textContent = '';
  changed();
  $('#summary').innerHTML = summary(getDraft());
}
document.addEventListener('click', (ev) => {
  const b = ev.target.closest('[data-act]');
  if (b && !b.disabled) act(b.dataset.act);
});
document.addEventListener('input', (ev) => {
  const node = ev.target;
  if (node.name === 'collectionWindow') {
    $('#bookingForm .error').textContent = '';
    return;
  }
  if (node.id === 'search') {
    search = node.value;
    return results();
  }
  if (node.id === 'filter') {
    filter = node.value;
    return results();
  }
  if (!node.closest('#moveForm') || !node.name) return;
  const d = getDraft();
  if (node.name === 'extras')
    d.extras = [...document.querySelectorAll('input[name="extras"]:checked')].map((n) => n.value);
  else d[node.name] = node.value;
  updated();
});
document.addEventListener('submit', (ev) => {
  ev.preventDefault();
  if ($('#main').inert || !$('#main').contains(ev.target)) return;
  if (ev.target.id === 'accessForm') return signIn(ev.target);
  if (ev.target.id === 'moveForm') return submitRequest();
  if (ev.target.id === 'bookingForm') return reviewBooking(ev.target);
  if (ev.target.id === 'priceForm') {
    const values = new FormData(ev.target);
    transition(ev.target.dataset.quote, 'Quoted', {
      amount: Number(values.get('amount')),
      comment: values.get('comment').trim(),
    });
  }
});
window.addEventListener('hashchange', render);

window.addEventListener('pageshow', (ev) => {
  if (ev.persisted) location.reload();
});
if (sessionId) signIn();
else startScreen();
