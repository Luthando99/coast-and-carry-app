'use strict';
const MOVES = (() => {
  const cities = ['Durban', 'Johannesburg', 'Cape Town'];
  const access = [
    'Ground floor',
    'Lift available',
    '1 flight of stairs',
    '2 flights of stairs',
    '3 flights of stairs',
    '4+ flights of stairs',
  ];
  const items = [
    ['sofa', 'Sofa', 'Sofa'],
    ['chair', 'Armchair', 'Armchair'],
    ['box', 'Moving box', 'Package'],
    ['bed', 'Bed', 'BedDouble'],
    ['table', 'Table', 'Table2'],
    ['fridge', 'Fridge', 'Refrigerator'],
    ['washer', 'Washing machine', 'WashingMachine'],
    ['tv', 'Television', 'Tv'],
    ['other', 'Other item', 'Boxes'],
  ];
  const extra = [
    ['packing', 'Packing assistance'],
    ['assembly', 'Furniture assembly'],
  ];
  function today(n = 0) {
    const offset = new Date(Date.now() + 7200000 + n * 86400000);
    return offset.toISOString().slice(0, 10);
  }
  function fresh() {
    return {
      from: '',
      to: '',
      pickup: '',
      dropoff: '',
      date: '',
      stairs: '',
      endAccess: '',
      notes: '',
      qty: {},
      extras: [],
      name: '',
      phone: '',
      email: '',
    };
  }
  function sample() {
    return {
      ...fresh(),
      from: 'Durban',
      to: 'Johannesburg',
      pickup: 'Berea',
      dropoff: 'Melville',
      date: today(14),
      stairs: access[4],
      endAccess: access[0],
      notes: 'The sofa is on the third floor with no lift. The entrance is around the back.',
      qty: { sofa: 1, box: 4 },
      extras: [],
      name: 'Sam Demo',
      phone: '000 000 0000',
      email: 'sam@example.com',
    };
  }
  function count(d) {
    return items.reduce((t, [id]) => t + (d.qty[id] || 0), 0);
  }
  function validStep(d, k) {
    if (k === 0)
      return (
        cities.includes(d.from) &&
        cities.includes(d.to) &&
        d.pickup.trim() &&
        d.dropoff.trim() &&
        (d.from !== d.to || d.pickup.trim().toLowerCase() !== d.dropoff.trim().toLowerCase()) &&
        d.date >= today() &&
        d.date <= today(365) &&
        access.includes(d.stairs) &&
        access.includes(d.endAccess)
      );
    if (k === 1) return count(d) > 0 && (!d.qty.other || !!d.notes.trim());
    if (k === 2)
      return (
        d.name.trim().length >= 2 &&
        /^\S+@\S+\.\S+$/.test(d.email.trim()) &&
        /^(0\d{9}|\+27\d{9})$/.test(d.phone.replace(/[\s()-]/g, ''))
      );
    return false;
  }
  const labels = ['Requested', 'Quoted', 'Accepted', 'Declined'];
  return { cities, access, extra, items, today, sample, fresh, count, validStep, labels };
})();
