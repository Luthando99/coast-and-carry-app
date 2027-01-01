'use strict';

const pickupHours = { Morning: '08:00–12:00', Afternoon: '13:00–17:00' };

function bookingAction(quote, booking) {
  if (booking)
    return `<div class="stack noPrint">
      <div class="split wrap"><strong>${booking.id}</strong>${tag(booking.status)}</div>
      ${nav('bookings/' + booking.id, 'View booking', 'btn', 'CalendarCheck2')}
    </div>`;
  return `<div class="stack noPrint">
    <p>Choose a collection window for ${fmt(quote.d.date)}. The mover will review your request.</p>
    ${nav('bookings/' + quote.id, 'Book my move', 'btn', 'CalendarDays')}
  </div>`;
}

function bookingPage(target, quote, bookings, windows) {
  let content;
  const saved = bookings.find(b => b.id === target || b.quoteId === target);
  if (!target) content = bookingList(bookings);
  else if (saved) {
    // Reloading a completed form must lead back to the same booking.
    if (target !== saved.id) history.replaceState(null, '', '#bookings/' + saved.id);
    content = bookingDetail(saved);
  } else if (quote?.status === 'Accepted' && windows) {
    data.detail = quote;
    content = bookingForm(quote, windows);
  } else {
    content = `<div class="panel empty"><h1>Booking unavailable</h1>
      <p>Check the reference and the account you’re signed in to.</p>
      ${nav('bookings', 'My bookings')}</div>`;
  }
  $('#main').innerHTML = `<section class="wide page bookings">${content}</section>`;
}

function bookingList(bookings) {
  const rows = bookings.map(b => `<li>
    <a class="record" href="#bookings/${b.id}">
      <span class="ref">${b.id}</span>
      <span class="places"><strong>${e(b.from)} to ${e(b.to)}</strong>
        <small>${fmt(b.collectionDate)} · ${pickupHours[b.collectionWindow]} SAST</small></span>
      <span class="customer"><strong>${rand(b.amount)}</strong><small>Quote ${b.quoteId}</small></span>
      ${tag(b.status)}${icon('ChevronRight')}
    </a>
  </li>`);
  return `<div class="intro split wrap">
    <div><h1>My bookings</h1><p class="muted">Track collection requests and the mover’s decisions.</p></div>
    ${btn('reload', 'Refresh bookings', 'btn secondary', 'RotateCcw')}
  </div>` + (rows.length ? `<ul class="list">${rows.join('')}</ul>` :
    `<div class="panel empty">
      <div class="circle">${icon('CalendarDays')}</div>
      <h2>No bookings yet</h2><p class="muted">Open an accepted quote to request a collection window.</p>
      ${nav('quotes', 'View my quotes', 'btn', 'FileText')}
    </div>`);
}

function windowOption(name, state) {
  const open = state === 'Open';
  const graphic = name === 'Morning'
    ? '<path d="M2 17h20M5 21h14M6 17a6 6 0 0 1 12 0M12 3v4M3 8l3 3M21 8l-3 3"/>'
    : '<circle cx="12" cy="12" r="5"/><path d="M12 1v3M12 20v3M1 12h3M20 12h3M4 4l2 2M18 18l2 2M4 20l2-2M18 6l2-2"/>';
  return `<label class="window-option">
    <input type="radio" name="collectionWindow" value="${name}" ${open ? 'required' : 'disabled'}>
    <svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor"
      stroke-width="1.8" stroke-linecap="round">${graphic}</svg>
    <strong>${name}</strong><span>${pickupHours[name]}</span>
    ${open ? '' : `<small>${state === 'Taken' ? 'Fully booked' : 'Closed'}</small>`}
  </label>`;
}

function bookingForm(q, windows) {
  const available = windows.morning === 'Open' || windows.afternoon === 'Open';
  return `${nav('quotes/' + q.id, 'Back to quote ' + q.id, 'text', 'FileText')}
    <div class="work"><h1>Book my move</h1></div>
    <div class="layout work">
      <form class="panel" id="bookingForm" data-quote="${q.id}">
        <div class="split wrap">
          <h2>Collection window</h2>
          <strong class="flex pickup-date">${icon('CalendarDays')}${fmt(q.d.date)}</strong>
        </div>
        <p class="desc">All times are in South African Standard Time (SAST).</p>
        <fieldset class="windows" aria-label="Choose a collection window">
          ${windowOption('Morning', windows.morning)}
          ${windowOption('Afternoon', windows.afternoon)}
        </fieldset>
        ${available ? help('Your mover needs to confirm the time. You can request one window per quote.')
          : help('No windows are available on this date. Start a new quote to choose another date.')}
        <div class="error" role="alert"></div>
        <div class="split wrap work">
          ${btn('reload', 'Refresh times', 'text', 'RotateCcw')}
          ${available ? `<button type="submit" class="btn">Request booking ${icon('MoveRight')}</button>`
            : nav('plan', 'Plan a move', 'btn', 'Truck')}
        </div>
      </form>
      <aside class="panel trip">
        <div class="trip-art" aria-hidden="true"></div>
        <div class="split wrap"><h2>Move summary</h2>${tag('Accepted')}</div>
        ${route(q.d)}
        <div class="line">${facts([['Quote', q.id, 'FileText'], ['Inventory', itemCount(q.d), 'Package']])}</div>
        <div class="split wrap line"><strong>Agreed price</strong><strong class="agreed">${rand(q.offer.amount)}</strong></div>
      </aside>
    </div>`;
}

function bookingDetail(b) {
  const state = {
    Pending: ['Clock3', 'Awaiting mover confirmation', 'Your request is saved. The mover still needs to confirm the collection window.'],
    Confirmed: ['CalendarCheck2', 'Collection confirmed', 'The mover has confirmed this window for your demo move.'],
    Rejected: ['CircleAlert', 'Request rejected', 'The mover declined this window. Your quote stays accepted. For a different date, start a new quote.'],
  }[b.status];
  return `${nav('bookings', 'All my bookings', 'text', 'ClipboardList')}
    <article class="panel booking-detail work">
      <div class="split wrap"><strong class="flex">${icon('CalendarDays')}${b.id}</strong>${tag(b.status)}</div>
      <h1 class="work">${e(b.from)} to ${e(b.to)}</h1>
      <div class="booking-state ${b.status}">
        ${icon(state[0])}<div><h2>${state[1]}</h2><p class="desc">${state[2]}</p></div>
      </div>
      ${facts([
        ['Collection date', fmt(b.collectionDate), 'CalendarDays'],
        ['Window', b.collectionWindow + ' · ' + pickupHours[b.collectionWindow] + ' SAST', 'Clock3'],
        ['Agreed price', rand(b.amount), 'Banknote'],
      ])}
      <div class="line split wrap noPrint">
        ${nav('quotes/' + b.quoteId, 'View quote ' + b.quoteId, 'text', 'FileText')}
        ${btn('reload', 'Refresh status', 'btn secondary', 'RotateCcw')}
      </div>
      <p class="small work">Local demo only. No payment or real vehicle reservation.</p>
    </article>`;
}

function reviewBooking(form) {
  const q = displayedQuote();
  const windowName = new FormData(form).get('collectionWindow');
  if (view !== 'bookings' || !q || form.dataset.quote !== q.id || !pickupHours[windowName] || form.inert) return;
  modal('Request this collection?',
    `<p class="desc">${q.id} · ${e(q.d.from)} to ${e(q.d.to)} · ${rand(q.offer.amount)}</p>
     <p class="work"><strong>${fmt(q.d.date)} · ${windowName}</strong><br>${pickupHours[windowName]} SAST</p>
     <p class="desc">You can’t change the window after sending. The mover must confirm it. No payment will be taken.</p>`,
    'sendBooking', 'Send request', false, q.id);
  $('#dialog').dataset.collectionWindow = windowName;
}

async function sendBooking({ quote, collectionWindow }) {
  const q = displayedQuote();
  const form = $('#bookingForm');
  if (!form || form.inert || !q || q.id !== quote || form.dataset.quote !== quote ||
      new FormData(form).get('collectionWindow') !== collectionWindow) return;
  const generation = loadId;
  const current = () => generation === loadId && displayedQuote() === q;
  form.inert = true;
  form.setAttribute('aria-busy', 'true');
  try {
    const b = await api('quotes/' + q.number + '/booking', { collectionWindow });
    if (current()) go('bookings/' + b.id);
  } catch (err) {
    if (!current()) return;
    if (err.status === 401) return startScreen(err.message);
    if (err.status === 409 || err.status === 404) {
      // Another tab may have booked the quote, or the selected window just closed.
      await render();
      if (loadId === generation + 1 && displayedQuote()?.id === quote && $('#bookingForm'))
        showError(err.message);
      return;
    }
    form.inert = false;
    form.removeAttribute('aria-busy');
    showError('Could not verify your request. Check My bookings or try the same window again.');
  }
}
