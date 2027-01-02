import AxeBuilder from '@axe-core/playwright';
import { expect, GONE_ID, listingId, photoId, test, openAll } from './fixtures';

test.describe('language', () => {
  test('/ picks the language from the browser, Myanmar first', async ({ request }) => {
    const en = await request.get('/', { headers: { 'Accept-Language': 'en-GB,en;q=0.9' }, maxRedirects: 0 });
    expect(en.status()).toBe(302);
    expect(en.headers()['location']).toMatch(/\/en$/);
    expect(en.headers()['vary']).toContain('Accept-Language');
    const other = await request.get('/', { headers: { 'Accept-Language': 'fr-FR' }, maxRedirects: 0 });
    expect(other.headers()['location']).toMatch(/\/my$/);
  });

  test('pages link both languages with hreflang and switch language in place', async ({ watched: page }) => {
    await page.goto('/my/mrt');
    await expect(page.locator('html')).toHaveAttribute('lang', 'my');
    await expect(page.locator('link[rel="alternate"][hreflang="en"]')).toHaveAttribute('href', 'http://localhost:3100/en/mrt');
    await expect(page.locator('link[rel="alternate"][hreflang="x-default"]')).toHaveAttribute('href', 'http://localhost:3100/my/mrt');
    await page.getByRole('link', { name: 'English' }).click();
    await expect(page).toHaveURL(/\/en\/mrt$/);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Rooms near MRT and LRT stations');
  });

  test('unknown languages and pages are 404 with noindex', async ({ request }) => {
    for (const path of ['/fr/search', '/en/nothing-here']) {
      const response = await request.get(path);
      expect(response.status()).toBe(404);
      expect(await response.text()).toContain('noindex');
    }
  });
});

test.describe('search', () => {
  test('home page form searches by station and keeps the filters in the URL', async ({ watched: page, request }) => {
    await page.goto('/en');
    await expect(page.getByRole('heading', { name: 'Newest rooms' })).toBeVisible();
    await expect(page.getByRole('article')).not.toHaveCount(0);
    const bar = page.getByLabel('MRT station, area or postal code');
    await bar.fill('synthetic harbourside');
    await page.getByRole('button', { name: 'Search' }).click();
    await expect(page).toHaveURL(/\/en\/search\?station=101$/);
    await expect(page.getByRole('link', { name: 'Remove Synthetic Harbourside (SN1 / SE4)' })).toBeVisible();
    await expect(page.getByLabel('Add another station or area')).toHaveValue('');
    await page.getByText('Filters', { exact: true }).click();
    await page.getByLabel('Distance from the station').selectOption('800');
    await page.getByLabel('What the price covers').selectOption('per_room');
    await page.getByLabel('Maximum monthly price (S$)').fill('1200');
    await page.getByRole('button', { name: 'Show rooms' }).click();
    await expect(page).toHaveURL(/\/en\/search\?station=101&distance=800&basis=per_room&max=1200$/);
    await expect(page.locator('summary').first()).toHaveText('Filters1');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Rooms near Synthetic Harbourside (SN1 / SE4)');
    await expect(page.getByRole('article')).toHaveCount(20);
    const searches = await (await request.get('http://127.0.0.1:5199/__searches')).json();
    expect(searches).toContainEqual(
      expect.objectContaining({
        filter: { filterVersion: 1, country: 'SG', location: { stations: [101], maxDistanceM: 800 }, price: { basis: 'per_room', max: 1200 }, sort: 'best_match' },
        query: { pageSize: '20' },
        language: 'en',
      }),
    );
  });

  test('stations and areas are added one after the other, keep the filters and can be taken away', async ({ watched: page, request }) => {
    await page.goto('/en/search?station=101&photos=1');
    const bar = page.getByLabel('Add another station or area');
    await bar.fill('Central Town (area)');
    await bar.press('Enter');
    await expect(page).toHaveURL(/\/en\/search\?station=101&area=2&.*photos=1$/);
    // Two stations have this name: both are added.
    await bar.fill('Synthetic Garden');
    await bar.press('Enter');
    await expect(page).toHaveURL(/station=101&station=102&station=103&area=2/);
    await expect(bar).toHaveValue('');
    await expect(page.locator('.places li')).toHaveCount(4);
    const searches = await (await request.get('http://127.0.0.1:5199/__searches')).json();
    expect(searches).toContainEqual(expect.objectContaining({ filter: expect.objectContaining({ location: { stations: [101, 102, 103], areas: [2], maxDistanceM: 1000 }, hasPhotos: true }) }));
    await page.getByRole('link', { name: 'Remove Synthetic Garden (SN2)' }).click();
    await expect(page).toHaveURL(/\/en\/search\?station=101&station=103&area=2/);
    await page.getByText('Filters', { exact: true }).click();
    await page.getByRole('link', { name: 'Clear filters' }).click();
    await expect(page).not.toHaveURL(/photos/);
    await expect(page.locator('.places li')).toHaveCount(3);
    for (let left = 3; left > 0; left--) {
      await page.locator('.places a').first().click();
      await expect(page.locator('.places li')).toHaveCount(left - 1);
    }
    await expect(page.getByLabel('MRT station, area or postal code')).toHaveValue('');
  });

  test('rooms can be filtered by amenities, which stay chosen on the next pages', async ({ watched: page, request }) => {
    await page.goto('/en/search?station=102');
    await page.getByText('Filters', { exact: true }).click();
    await page.getByText('Amenities', { exact: true }).click();
    await expect(page.getByText('Only rooms that state everything you choose are shown.')).toBeVisible();
    await expect(page.getByLabel('Old cooker')).toHaveCount(0);
    await page.getByRole('group', { name: 'In the room' }).getByLabel('Air conditioning').check();
    await page.getByLabel('Wi-Fi').check();
    await page.getByRole('button', { name: 'Search' }).click();
    await expect(page).toHaveURL(/amenity=1&amenity=6/);
    const searches = await (await request.get('http://127.0.0.1:5199/__searches')).json();
    expect(searches).toContainEqual(expect.objectContaining({ filter: expect.objectContaining({ location: { stations: [102], maxDistanceM: 1000 }, requiredAmenities: [1, 6] }) }));
    await expect(page.getByRole('link', { name: 'More rooms' })).toHaveAttribute('href', /amenity=1&amenity=6&cursor=c2/);
    await page.getByText('Filters', { exact: true }).click();
    await expect(page.getByLabel('Wi-Fi')).toBeChecked();
    await expect(page.getByLabel('Fan')).not.toBeChecked();

    // One that is no longer offered can still be removed.
    await page.goto('/my/search?amenity=9');
    await expect(page.getByLabel('Old cooker (ရွေး၍ မရတော့ပါ)')).toBeChecked();
  });

  test('every filter of the app is offered, sent and kept', async ({ watched: page, request }) => {
    await page.goto('/en/search');
    await page.getByText('Filters', { exact: true }).click();
    await page.getByLabel('MRT station, area or postal code').fill('Central Town (area)');
    await page.getByLabel('Maximum deposit (S$)').fill('900');
    await page.getByLabel('Move in by').fill('2027-02-01');
    for (const group of ['Room type', 'Bathroom', 'Furnishing', 'Bed', 'People', 'For gender', 'Cooking', 'House rules', 'Advertiser and photos']) {
      await page.locator('summary').getByText(group, { exact: true }).click();
    }
    // Nobody's number can be checked yet (D-09), so this choice is only there for links that already use it.
    await expect(page.getByLabel('Contact number confirmed')).toHaveCount(0);
    for (const choice of ['Master room', 'Attached bathroom', 'Fully furnished', 'Queen bed', 'Light cooking', 'Owner', 'Couples welcome', 'Only rooms with photos']) {
      await page.getByLabel(choice, { exact: true }).check();
    }
    await page.getByLabel('People moving in').selectOption('2');
    await page.getByLabel('Most people sharing the room').selectOption('3');
    await page.getByRole('group', { name: 'Smoking' }).getByLabel('Not allowed').check();
    await page.getByRole('group', { name: 'Pets' }).getByLabel('Allowed', { exact: true }).check();
    await page.getByLabel('Owner lives there').selectOption('no');
    await page.getByLabel('For gender').selectOption('female');
    await page.getByRole('button', { name: 'Search' }).click();
    await expect(page).toHaveURL(/area=2/);
    const searches = await (await request.get('http://127.0.0.1:5199/__searches')).json();
    expect(searches).toContainEqual(
      expect.objectContaining({
        filter: {
          filterVersion: 1,
          country: 'SG',
          location: { areas: [2] },
          maxDeposit: 900,
          roomTypes: ['master'],
          cooking: ['light'],
          bathroomTypes: ['attached'],
          furnishing: ['full'],
          bedTypes: ['queen'],
          smoking: ['not_allowed'],
          pets: ['allowed'],
          advertiserTypes: ['owner'],
          groupSize: 2,
          maxSharing: 3,
          ownerStaying: 'no',
          forGender: 'female',
          couplesWelcome: true,
          hasPhotos: true,
          availability: { moveIn: '2027-02-01' },
          sort: 'best_match',
        },
      }),
    );

    // The groups in use are open again, and the next page keeps the filters.
    await page.getByText('Filters', { exact: true }).click();
    await expect(page.getByRole('group', { name: 'Smoking' }).getByLabel('Not allowed')).toBeChecked();
    await expect(page.getByRole('link', { name: 'Remove Central Town (area)' })).toBeVisible();
    await expect(page.getByLabel('People moving in')).toHaveValue('2');
    await expect(page.getByLabel('For gender')).toHaveValue('female');
    await expect(page.getByLabel('Couples welcome')).toBeChecked();
    await expect(page.getByRole('link', { name: 'More rooms' })).toHaveAttribute('href', /area=2.*pets=allowed.*cursor=c2/);
  });

  test('a card says when a room is only for women or only for men, and nothing otherwise', async ({ watched: page }) => {
    await page.goto('/en/search');
    const card = (n: number) => page.locator('.card').filter({ has: page.getByRole('link', { name: `Synthetic room ${n}`, exact: true }) });
    await expect(card(1).getByText('Female only')).toBeVisible();
    await expect(card(2).getByText('Male only', { exact: true })).toBeVisible();
    for (const n of [3, 4]) await expect(card(n)).not.toContainText(/only|both/i);
  });

  test('an older link that asks for confirmed contacts can still switch that off', async ({ watched: page }) => {
    await page.goto('/en/search?verified=1');
    await page.getByText('Filters', { exact: true }).click();
    const choice = page.getByLabel('Contact number confirmed', { exact: true });
    await expect(choice).toBeChecked();
    await choice.uncheck();
    await page.getByRole('button', { name: 'Search' }).click();
    await expect(page).not.toHaveURL(/verified/);
  });

  test('search words are sent, shown above the rooms and removed with one tap', async ({ watched: page, request }) => {
    await page.goto('/en');
    // Words that are no place are searched for.
    await page.getByLabel('MRT station, area or postal code').fill('condo <pool>');
    await page.getByRole('button', { name: 'Search' }).click();
    await expect(page).toHaveURL(/q=condo/);
    const searches = await (await request.get('http://127.0.0.1:5199/__searches')).json();
    expect(searches).toContainEqual(
      expect.objectContaining({ filter: { filterVersion: 1, country: 'SG', keywords: 'condo <pool>', sort: 'best_match' } }),
    );
    await expect(page.getByRole('link', { name: 'More rooms' })).toHaveAttribute('href', /q=condo.*cursor=c2/);
    await page.getByRole('link', { name: 'Remove “condo <pool>”' }).click();
    await expect(page).toHaveURL(/\/en\/search$/);
    await expect(page.getByRole('link', { name: 'Remove “condo <pool>”' })).toHaveCount(0);
  });

  test('a postal code on the home page finds the nearest rooms first and stays through the pages', async ({ watched: page, request }) => {
    await page.goto('/en');
    const bar = page.getByLabel('MRT station, area or postal code');
    await bar.fill('560123');
    await page.getByRole('button', { name: 'Search' }).click();
    await page.getByText('Filters', { exact: true }).click();
    await page.getByLabel('Distance from the postal code').selectOption('3000');
    await page.getByRole('button', { name: 'Show rooms' }).click();
    await expect(page).toHaveURL(/within=3000/);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Rooms near 560123');
    await expect(page.getByRole('article').first()).toContainText('About 900 m from 560123');
    await expect(page.getByRole('article').nth(1)).toContainText('About 1.0 km from 560123');
    const searches = await (await request.get('http://127.0.0.1:5199/__searches')).json();
    expect(searches).toContainEqual(
      expect.objectContaining({
        filter: { filterVersion: 1, country: 'SG', location: { point: { lat: 1.301, lng: 103.812, radiusM: 3000, postalCode: '560123' } }, sort: 'nearest_point' },
      }),
    );
    await page.getByRole('link', { name: 'More rooms' }).click();
    await expect(page).toHaveURL(/\/en\/search\?postal=560123&within=3000&cursor=c2$/);

    // Another order can be chosen and is kept.
    await page.getByText('Filters', { exact: true }).click();
    await expect(page.getByLabel('Sort')).toHaveValue('');
    await expect(page.getByRole('link', { name: 'Remove 560123' })).toBeVisible();
    await page.getByLabel('Sort').selectOption({ label: 'Best match' });
    await page.getByRole('button', { name: 'Search' }).click();
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Rooms near 560123');
    await page.getByText('Filters', { exact: true }).click();
    await expect(page.getByLabel('Sort')).toHaveValue('best_match');
  });

  test('an unknown postal code, or one that cannot be looked up, says so and shows no other rooms', async ({ watched: page }) => {
    await page.goto('/en/search?postal=999999');
    await expect(page.getByRole('status')).toContainText('This postal code was not found.');
    await expect(page.getByRole('article')).toHaveCount(0);
    await expect(page.getByRole('link', { name: 'Remove 999999' })).toBeVisible();
    await page.goto('/my/search?postal=888888&station=101');
    await expect(page.getByRole('status')).toContainText('စာတိုက်သင်္ကေတကို ယခု ရှာ၍မရသေးပါ။');
    await expect(page.getByRole('article')).toHaveCount(0);
  });

  test('a station and an area together are not called "near" the station', async ({ watched: page }) => {
    await page.goto('/en/search?station=101&area=4');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Rooms for rent');
  });

  test('results page through with the cursor and are never indexed', async ({ watched: page }) => {
    await page.goto('/en/search?station=101');
    await expect(page.locator('meta[name="robots"]').first()).toHaveAttribute('content', /noindex/);
    const card = page.getByRole('article').first();
    await expect(card).toContainText('S$801 / month');
    await expect(card).toContainText('whole room');
    await expect(card).toContainText('Nearest MRT: Synthetic Harbourside');
    await expect(card).toContainText('About 410 m (straight line)');
    await page.getByRole('link', { name: 'More rooms →' }).click();
    await expect(page).toHaveURL(/cursor=c2/);
    // 21–25, without item 25, whose price has no known basis.
    await expect(page.getByRole('article')).toHaveCount(4);
    await expect(page.getByText('That is all the rooms for this search.')).toBeVisible();
  });

  test('a stale cursor offers a fresh search; empty results say so', async ({ watched: page }) => {
    await page.goto('/en/search?station=101&cursor=stale');
    await expect(page.getByRole('status')).toContainText('The results changed while you were scrolling.');
    await page.getByRole('link', { name: 'Search again' }).click();
    await expect(page).toHaveURL(/\/en\/search\?station=101$/);
    await page.goto('/en/search?station=101&cursor=forged');
    await expect(page.getByRole('link', { name: 'Search again' })).toBeVisible();
    await page.goto('/en/search?station=105');
    await expect(page.getByRole('heading', { name: 'No rooms match' })).toBeVisible();
  });

  test('a rate-limited search shows a message, not an error page', async ({ watched: page }) => {
    await page.goto('/my/search?station=106');
    await expect(page.getByRole('status')).toContainText('အချိန်တိုအတွင်း');
  });
});

test('the cards say when a room was listed; an older one without how long ago', async ({ watched: page }) => {
  await page.goto('/en/search');
  await expect(page.getByRole('article').first().getByText('Listed Dec 1, 2026', { exact: true })).toBeVisible();
});

test.describe('listing page', () => {
  test('a landed house shows its town and no street', async ({ watched: page }) => {
    await page.goto(`/en/listings/${listingId(7)}`);
    await expect(page.getByRole('region', { name: 'Location' })).toContainText('Synthetic Town');
    expect(await page.content()).not.toContain('Synthetic Avenue');
    // Its nearest station is named without a distance (K-229).
    await expect(page.locator('.on-map .station')).toHaveText(/Nearest MRT: Synthetic Harbourside\s*$/);
    // Too few views are not shown.
    await expect(page.getByText('Posted Dec 1, 2026 · Ad number 100007', { exact: true })).toBeVisible();
    await page.goto(`/my/listings/${listingId(7)}`);
    await expect(page.getByText('ဆင်သက်တစ် မြို့')).toBeVisible();
  });

  test('shows the listing with unknowns as "Not stated" and only street and building', async ({ watched: page }) => {
    const response = await page.goto(`/en/listings/${listingId(3)}`);
    expect(response?.status()).toBe(200);
    await expect(page).toHaveTitle('Synthetic room 3 · TohEain');
    await expect(page.locator('meta[name="description"]')).toHaveAttribute('content', 'S$803 a month (whole room). Whole room, HDB flat. Available from Jan 15, 2040.');
    await expect(page.locator('link[rel="canonical"]')).toHaveAttribute('href', `http://localhost:3100/en/listings/${listingId(3)}`);
    await expect(page.locator('meta[property="og:title"]')).toHaveAttribute('content', 'Synthetic room 3');
    await expect(page.getByText('Posted Dec 1, 2026 · Ad number 100003 · Views: 25')).toBeVisible();
    await expect(page.locator('.on-map .station')).toContainText('Nearest MRT: ');
    const agentFee = page.locator('.fact').filter({ hasText: 'Agent fee' });
    await expect(agentFee.locator('dd')).toHaveText('Not stated');
    await expect(page.locator('.fact').filter({ hasText: 'Deposit' }).locator('dd')).toHaveText('1 month of rent');
    await expect(page.getByText('Synthetic Court, Synthetic Avenue 1')).toBeVisible();
    await expect(page.getByText('CEA R000000Z (declared by the agent)')).toBeVisible();
    await expect(page.getByText('This advertiser also answers on WhatsApp')).toBeVisible();
    await expect(page.getByRole('region', { name: 'Posted by' }).getByText('Contact number confirmed')).toBeVisible();
    await expect(page.getByText('We did not check the person or the room.', { exact: false })).toBeVisible();
    // Description markup is text, never HTML.
    await expect(page.getByText('<script>window.__xss = 1</script>', { exact: false })).toBeVisible();
    expect(await page.evaluate(() => (window as unknown as { __xss?: number }).__xss)).toBeUndefined();
  });

  test('similar rooms stand under an ad, and its station can be seen on a map', async ({ watched: page, request }) => {
    await page.goto(`/en/listings/${listingId(3)}`);
    const similar = page.getByRole('region', { name: 'Similar rooms' });
    await expect(similar.getByRole('article')).toHaveCount(3);
    // Never the ad itself.
    await expect(similar.locator(`a[href$="${listingId(3)}"]`)).toHaveCount(0);
    const searches = await (await request.get('http://127.0.0.1:5199/__searches')).json();
    expect(searches).toContainEqual(expect.objectContaining({
      filter: { filterVersion: 1, country: 'SG', location: { stations: [101], maxDistanceM: 1000 }, price: { basis: 'per_room', min: 602, max: 1004 }, sort: 'best_match' },
      query: { pageSize: '4', counted: 'false' },
    }));
    expect(await page.getByRole('link', { name: 'Show on map' }).getAttribute('href')).toMatch(/^https:\/\/www\.google\.com\/maps\/search\/\?api=1&query=.*MRT\+Station\+%28SN1%2FSE4%29\+Singapore$/);
    await similar.getByRole('link', { name: /^More rooms near / }).click();
    await expect(page).toHaveURL(/\/en\/search\?station=101&basis=per_room&min=602&max=1004$/);
  });

  test('amenities are named by group, and an ad without any says "Not stated", never "no"', async ({ watched: page }) => {
    const amenities = page.getByRole('region', { name: 'Amenities' });
    await page.goto(`/en/listings/${listingId(1)}`);
    await expect(amenities).toContainText('In the homeWi-Fi, Old cooker');
    await expect(amenities).not.toContainText('In the room');
    await expect(amenities).toContainText('Ask the advertiser about anything not listed here.');
    await page.goto(`/en/listings/${listingId(2)}`);
    await expect(amenities).toHaveText('AmenitiesNot stated');
    await page.goto(`/my/listings/${listingId(1)}`);
    await expect(page.getByRole('region', { name: 'ပါဝင်သည့် အရာများ' })).toContainText('ဝိုင်ဖိုင် (Wi-Fi)');
  });

  test('an ad says whom the room is for only when the advertiser did', async ({ watched: page }) => {
    await page.goto(`/en/listings/${listingId(1)}`);
    await expect(page.getByRole('region', { name: 'House rules' })).toContainText('For genderFemale');
    await page.goto(`/en/listings/${listingId(2)}`);
    await expect(page.getByRole('region', { name: 'House rules' })).not.toContainText('gender');
  });

  test('an ad says couples, air-con and floor only when the advertiser did', async ({ watched: page }) => {
    const main = page.locator('main');
    await page.goto(`/en/listings/${listingId(1)}`);
    for (const fact of ['CouplesWelcome', 'Air-con useCertain hours only', 'FloorHigh']) await expect(main).toContainText(fact);
    await page.goto(`/en/listings/${listingId(2)}`);
    await expect(page.getByRole('region', { name: 'House rules' })).toContainText('Cooking');
    for (const label of ['Couples', 'Air-con use', 'FloorHigh']) await expect(main).not.toContainText(label);
  });

  test('Myanmar page falls back to the English description', async ({ watched: page }) => {
    await page.goto(`/my/listings/${listingId(3)}`);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('ဆင်သက်တစ် အခန်း 3');
    await expect(page.getByText('A synthetic description.')).toBeVisible();
  });

  test('an API failure or a price without a basis is a server error, not a page', async ({ request }) => {
    expect((await request.get(`/en/listings/${listingId(902)}`)).status()).toBe(500);
    expect((await request.get(`/en/listings/${listingId(903)}`)).status()).toBe(500);
  });

  test('removed, unknown and malformed listings are 404 with noindex (FR-WEB-03)', async ({ request }) => {
    for (const id of [GONE_ID, listingId(901), 'not-a-uuid', '../../search/v1/sitemap/listings']) {
      const response = await request.get(`/en/listings/${encodeURIComponent(id)}`);
      expect(response.status(), id).toBe(404);
      const html = await response.text();
      expect(html).toContain('<meta name="robots" content="noindex');
      expect(html).toContain(id === GONE_ID ? 'This room is no longer available' : 'Room not found');
    }
  });
});

test.describe('photos', () => {
  test('a result card shows the photos to go through, and says when there is none', async ({ watched: page }) => {
    const asked = new Set<string>();
    page.on('request', (r) => {
      if (r.url().includes('/photos/')) asked.add(new URL(r.url()).pathname);
    });
    await page.goto('/en/search?station=101');
    await expect(page.locator('.photo-strip')).toHaveCount(1);
    const cards = page.getByRole('article');
    await expect(cards.filter({ hasText: 'No photo available' })).toHaveCount((await cards.count()) - 1);
    const card = page.getByRole('article').filter({ hasText: 'Synthetic room 3' });
    const photos = card.locator('img');
    await expect(photos).toHaveCount(1);
    const loaded = (i: number) => photos.nth(i).evaluate((img: HTMLImageElement) => img.complete && img.naturalWidth);
    await photos.first().scrollIntoViewIfNeeded();
    await expect.poll(() => loaded(0)).toBeGreaterThan(0);
    await expect(card.locator('.position')).toHaveText('1 / 3');
    // Mobile data: only the cover until somebody goes to the photos.
    expect([...asked]).toEqual([`/photos/${photoId(1)}/card`]);

    // Keyboards and screen readers have one link, the title; the photos are for the mouse and fingers.
    await expect(card.getByRole('link')).toHaveCount(1);
    await expect(card.getByRole('button')).toHaveCount(0);
    await photos.first().hover();
    await expect(photos).toHaveCount(2);
    expect(asked).not.toContain(`/photos/${photoId(3)}/card`);
    await expect(card.locator('.previous')).toHaveAttribute('aria-disabled', 'true');
    for (const position of ['2 / 3', '3 / 3']) {
      await card.locator('.next').click();
      await expect(card.locator('.position')).toHaveText(position);
    }
    // One click too many at the last photo must not open the ad below the arrow.
    await card.locator('.next').click({ force: true });
    await expect(card.locator('.position')).toHaveText('3 / 3');
    await expect(page).toHaveURL(/\/en\/search/);
    await expect.poll(() => loaded(2)).toBeGreaterThan(0);
    expect(asked).toContain(`/photos/${photoId(3)}/card`);
    await card.locator('.previous').click();
    await expect(card.locator('.position')).toHaveText('2 / 3');

    await photos.nth(1).click({ position: { x: 90, y: 30 } });
    await expect(page).toHaveURL(new RegExp(`/en/listings/${listingId(3)}$`));
  });

  for (const path of ['/en/search?station=101', `/en/listings/${listingId(3)}`]) {
    test(`the photos can be swiped without JavaScript on ${path}`, async ({ browser }) => {
      const context = await browser.newContext({ javaScriptEnabled: false, viewport: { width: 400, height: 800 } });
      const page = await context.newPage();
      await page.goto(path);
      const strip = page.locator('.photo-strip ul');
      await strip.scrollIntoViewIfNeeded();
      await strip.hover();
      await page.mouse.wheel(300, 0);
      const second = page.locator('.photo-strip li').nth(1);
      await expect.poll(async () => Math.abs(((await second.boundingBox())?.x ?? 999) - ((await strip.boundingBox())?.x ?? 0))).toBeLessThan(2);
      await expect(page.locator('.photo-strip .position')).toHaveCount(0);
      await expect(page.locator('.photo-strip img')).toHaveCount(3);
      await context.close();
    });
  }

  test('the ad page shows every photo in order; only the icon enlarges one, in a window of one size', async ({ watched: page }) => {
    const address = `/my/listings/${listingId(3)}`;
    await page.goto(address);
    const region = page.getByRole('region', { name: 'ဓာတ်ပုံများ' });
    const photos = region.getByRole('img');
    await expect(photos).toHaveCount(3);
    for (let i = 0; i < 3; i += 1) {
      await expect(photos.nth(i)).toHaveAttribute('src', `/photos/${photoId(i + 1)}/medium`);
      await expect(photos.nth(i)).toHaveAttribute('alt', `ဓာတ်ပုံ ${i + 1}`);
      await photos.nth(i).scrollIntoViewIfNeeded();
      await expect.poll(() => photos.nth(i).evaluate((img: HTMLImageElement) => img.complete && img.naturalWidth)).toBeGreaterThan(0);
    }

    // The keyboard goes through the photos, and the strip follows.
    const icons = region.getByRole('link');
    await expect(icons).toHaveCount(3);
    await expect(icons.nth(1)).toHaveAttribute('href', `/photos/${photoId(2)}/large`);
    await icons.nth(1).focus();
    await expect(region.locator('.position')).toHaveText('2 / 3');
    await photos.nth(1).hover();
    await region.locator('.next').click();
    await expect(region.locator('.position')).toHaveText('3 / 3');
    // Neither one click too many nor a click on the photo opens anything.
    await region.locator('.next').click({ force: true });
    await photos.nth(2).click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(page).toHaveURL(new RegExp(`${address}$`));

    await icons.nth(2).click();
    const popup = page.getByRole('dialog', { name: 'ဓာတ်ပုံများ' });
    await expect(popup.locator('.position')).toHaveText('3 / 3');
    await expect(popup.getByRole('img', { name: 'ဓာတ်ပုံ 3' })).toHaveAttribute('src', `/photos/${photoId(3)}/large`);
    const size = await popup.boundingBox();
    await popup.getByRole('button', { name: 'ယခင် ဓာတ်ပုံ' }).click();
    await expect(popup.locator('.position')).toHaveText('2 / 3');
    await page.keyboard.press('ArrowLeft');
    await expect(popup.locator('.position')).toHaveText('1 / 3');
    expect(await popup.boundingBox()).toEqual(size);
    expect((await new AxeBuilder({ page }).include('dialog').analyze()).violations).toEqual([]);
    await popup.getByRole('button', { name: 'ပိတ်မည်' }).click();
    await expect(popup).toHaveCount(0);
    // Closed windows are hidden at once and taken away a moment later.
    await expect(page.locator('dialog')).toHaveCount(0);
    // The page shows the photo that was last seen large.
    await expect(region.locator('.position')).toHaveText('1 / 3');
    await icons.first().click();
    await page.keyboard.press('Escape');
    await expect(popup).toHaveCount(0);
    await icons.first().click();
    await page.mouse.click(5, 5);
    await expect(popup).toHaveCount(0);

    await page.goto(`/my/listings/${listingId(4)}`);
    await expect(page.locator('.photos')).toHaveCount(0);
  });

  test('nobody can have photos resized, which would keep copies after an ad is removed', async ({ request }) => {
    for (const source of [`/photos/${photoId(1)}/large`, '/icon.svg', 'https://example.com/a.jpg']) {
      const response = await request.get(`/_next/image?url=${encodeURIComponent(source)}&w=640&q=75`);
      expect(response.status(), source).toBe(404);
      expect(response.headers()['content-security-policy'], source).toBeTruthy();
    }
  });

  test('the photo address serves only public JPEGs in known sizes', async ({ request }) => {
    const ok = await request.get(`/photos/${photoId(1)}/large`);
    expect(ok.status()).toBe(200);
    expect(ok.headers()).toMatchObject({ 'content-type': 'image/jpeg', 'cache-control': 'public, max-age=300', 'x-content-type-options': 'nosniff', 'x-robots-tag': 'noindex, nofollow' });
    const pushed = await request.get(`/photos/${photoId(1)}/medium.jpg`);
    expect(pushed.status()).toBe(200);
    expect(pushed.headers()).toMatchObject({ 'content-type': 'image/jpeg', 'cache-control': 'public, max-age=300' });
    for (const path of [`/photos/${photoId(9)}/large`, `/photos/${photoId(9)}/medium.jpg`, `/photos/${photoId(1)}/card.jpg`, `/photos/${photoId(1)}/original`, '/photos/not-a-uuid/thumb']) {
      const response = await request.get(path);
      expect(response.status(), path).toBe(404);
      expect(response.headers()['cache-control'], path).toContain('no-store');
    }
  });
});

test.describe('MRT pages', () => {
  test('index groups stations by line and links every station page', async ({ watched: page }) => {
    await page.goto('/en/mrt');
    await expect(page.getByRole('heading', { name: 'Synthetic North Line' })).toBeVisible();
    await expect(page.getByRole('link', { name: 'SN2 Synthetic Garden' })).toHaveAttribute('href', '/en/mrt/synthetic-garden-sn2');
    await expect(page.getByRole('link', { name: 'SE2 Synthetic Garden' })).toHaveAttribute('href', '/en/mrt/synthetic-garden-se2');
    // Natural order: SN1, SN2, SN10.
    const codes = await page.locator('section').filter({ hasText: 'Synthetic North Line' }).locator('.code').allTextContents();
    expect(codes).toEqual(['SN1', 'SN2', 'SN10']);
  });

  test('station page lists the nearest rooms and is indexable metadata-wise', async ({ watched: page, request }) => {
    await page.goto('/en/mrt/synthetic-harbourside');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Rooms for rent near Synthetic Harbourside MRT');
    await expect(page.getByText('Interchange')).toBeVisible();
    await expect(page.getByRole('article')).toHaveCount(20);
    const searches = await (await request.get('http://127.0.0.1:5199/__searches')).json();
    expect(searches).toContainEqual(
      expect.objectContaining({ filter: { filterVersion: 1, country: 'SG', location: { stations: [101], maxDistanceM: 1000 }, sort: 'nearest_mrt' }, query: { pageSize: '20', counted: 'false' } }),
    );
    await page.getByRole('link', { name: 'Search all rooms near Synthetic Harbourside' }).click();
    await expect(page).toHaveURL(/\/en\/search\?station=101&distance=1000&sort=nearest_mrt$/);
  });

  test('light-rail stations say LRT, and empty stations say so', async ({ watched: page }) => {
    await page.goto('/en/mrt/synthetic-hill');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Rooms for rent near Synthetic Hill LRT');
    await page.goto('/my/mrt/synthetic-quiet');
    await expect(page.getByText('ယခု ဆင်သက်တစ် တိတ်ဆိတ် အနီးတွင် အခန်း မရှိသေးပါ။')).toBeVisible();
  });

  test('unknown station is 404', async ({ request }) => {
    expect((await request.get('/en/mrt/nowhere')).status()).toBe(404);
  });

  test('a station page whose search is rate-limited is a server error, never an indexable page', async ({ request }) => {
    const response = await request.get('/en/mrt/synthetic-busy');
    expect(response.status()).toBe(500);
    expect(await response.text()).not.toContain('index, follow');
  });
});

test('the footer names the data sources and links to the licence', async ({ watched: page }) => {
  for (const lang of ['en', 'my']) {
    await page.goto(`/${lang}`);
    const footer = page.getByRole('contentinfo');
    await expect(footer).toContainText('LTA DataMall');
    await expect(footer.getByRole('link', { name: 'Open Data Licence' })).toHaveAttribute('href', 'https://data.gov.sg/open-data-licence');
  }
});

test('the account deletion page explains the steps, periods and contact, and is linked from the footer', async ({ watched: page }) => {
  await page.goto('/en');
  await page.getByRole('contentinfo').getByRole('link', { name: 'Delete your account' }).click();
  await expect(page).toHaveURL(/\/en\/account-deletion$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Delete your TohEain account');
  await expect(page.getByText('erased 14 days after your request')).toBeVisible();
  await expect(page.getByText('at most 30 days')).toBeVisible();
  await expect(page.getByText('A contact address will be published here')).toBeVisible();
  await page.goto('http://localhost:3101/my/account-deletion');
  await expect(page.getByRole('link', { name: 'privacy@shweeain.example' })).toHaveAttribute('href', 'mailto:privacy@shweeain.example');
});

test('the privacy notice names the operator and is linked, and does not exist without a name', async ({ watched: page, request }) => {
  await page.goto('http://localhost:3101/en');
  await expect(page.getByRole('contentinfo').getByRole('link', { name: 'Privacy notice' })).toHaveAttribute('href', '/en/privacy');
  await page.goto('http://localhost:3101/en/privacy');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Privacy notice');
  await expect(page.getByText('TohEain is run by Synthetic Operator, Singapore.')).toBeVisible();
  await expect(page.getByRole('main').getByRole('link', { name: 'privacy@shweeain.example' })).toHaveAttribute('href', 'mailto:privacy@shweeain.example');
  await expect(page.getByText('It is erased 14 days after your request, at the latest after 30.')).toBeVisible();
  await expect(page.getByText('Your acceptance of the terms of use')).toBeVisible();
  await page.goto('http://localhost:3101/my/privacy');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('ကိုယ်ရေးအချက်အလက် မူဝါဒ');
  await expect(page.getByText('Synthetic Operator')).toBeVisible();

  expect((await request.get('/en/privacy')).status()).toBe(404);
  expect(await (await request.get('/en')).text()).not.toContain('/en/privacy');
});

test('the help page explains, warns and says where to write, and does not exist without a contact', async ({ watched: page, request }) => {
  await page.goto('http://localhost:3101/en');
  await expect(page.getByRole('contentinfo').getByRole('link', { name: 'Help and safety' })).toHaveAttribute('href', '/en/help');
  await page.goto('http://localhost:3101/en/help');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Help and safety');
  await page.getByRole('main').getByRole('link', { name: 'Stay safe from scams' }).click();
  await expect(page).toHaveURL(/#safety$/);
  await expect(page.getByRole('heading', { name: 'Stay safe from scams' })).toBeInViewport();
  await expect(page.getByRole('link', { name: '1799' })).toHaveAttribute('href', 'tel:1799');
  await expect(page.getByText('TohEain is run by Synthetic Operator, Singapore.')).toBeVisible();
  await expect(page.getByRole('main').locator('a[href^="mailto:"]')).toHaveCount(1);
  await expect(page.getByRole('main').getByRole('link', { name: 'Terms of use' })).toHaveAttribute('href', '/en/terms');
  await page.goto('http://localhost:3101/my/help');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('အကူအညီနှင့် ဘေးကင်းရေး');

  expect((await request.get('/en/help')).status()).toBe(404);
  expect(await (await request.get('/en')).text()).not.toContain('/en/help');
});

test('the terms of use say what is not allowed and are linked, and do not exist without a name', async ({ watched: page, request }) => {
  await page.goto('http://localhost:3101/en');
  await expect(page.getByRole('contentinfo').getByRole('link', { name: 'Terms of use' })).toHaveAttribute('href', '/en/terms');
  await page.goto('http://localhost:3101/en/terms');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Terms of use');
  await expect(page.getByText('TohEain is run by Synthetic Operator, Singapore.')).toBeVisible();
  await expect(page.getByText('Nudity, sexual content, or offers of sexual services')).toBeVisible();
  await expect(page.getByText('You must be 18 or over.')).toBeVisible();
  await expect(page.getByRole('main').getByRole('link', { name: 'Privacy notice' })).toHaveAttribute('href', '/en/privacy');
  await page.goto('http://localhost:3101/my/terms');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('အသုံးပြုမှု စည်းကမ်းချက်များ');

  expect((await request.get('/en/terms')).status()).toBe(404);
  expect(await (await request.get('/en')).text()).not.toContain('/en/terms');
});

test('a suspended person downloads and deletes with the link from the email', async ({ watched: page, request }) => {
  const sent: string[] = [];
  page.on('request', (r) => sent.push(r.url()));
  await page.goto(`/en/my-data#${'a'.repeat(43)}`);
  await expect(page.getByText('30 Dec 2026, 12:00 (Singapore time)')).toBeVisible();
  const [file] = await Promise.all([page.waitForEvent('download'), page.getByRole('button', { name: 'Download' }).click()]);
  expect(file.suggestedFilename()).toMatch(/^toheain-data-\d{4}-\d{2}-\d{2}\.zip$/);
  await expect(page.getByRole('status')).toContainText('Your file is downloaded.');

  await page.getByRole('button', { name: 'Delete account' }).click();
  await page.getByRole('button', { name: 'Go back' }).click();
  await page.getByRole('button', { name: 'Delete account' }).click();
  await page.getByRole('button', { name: 'Yes, delete my account' }).click();
  await expect(page.getByText('Planned for 10 Jan 2027, 12:00')).toBeVisible();
  await page.getByRole('button', { name: 'Keep my account' }).click();
  await expect(page.getByRole('status')).toHaveText('Your account stays. It is still suspended.');
  await page.getByRole('link', { name: 'မြန်မာ' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('သင့်အချက်အလက်များ');
  await expect(page.getByRole('button', { name: 'ဒေါင်းလုဒ်လုပ်မည်' })).toBeVisible();
  // The secret is never part of an address a server sees.
  expect(sent.map((u) => u.split('#')[0]).filter((u) => u!.includes('aaaa'))).toEqual([]);

  const html = await request.get('/en/my-data');
  expect(await html.text()).toContain('noindex');
});

test('a link that is used up, wrong or missing says what to do', async ({ watched: page, request }) => {
  await page.goto(`/en/my-data#${'b'.repeat(43)}`);
  await page.getByRole('button', { name: 'Download' }).click();
  await expect(page.getByRole('main').getByRole('alert')).toContainText('as often as this link allows');
  for (const hash of [`#${'c'.repeat(43)}`, '#short', '']) {
    await page.goto('/en');
    await page.goto(`/en/my-data${hash}`);
    await expect(page.getByRole('main').getByRole('alert')).toContainText('This link does not work.');
  }

  expect((await request.post('/my-data/other', { data: { token: 'a'.repeat(43) } })).status()).toBe(404);
  expect((await request.post('/my-data/check', { data: 'x' })).status()).toBe(404);
});

test.describe('accessibility', () => {
  for (const path of ['/my', '/en', '/en/search', '/my/search?station=101', '/en/search?station=101', '/my/search?amenity=1', '/my/search?postal=560123', '/en/search?postal=999999', '/my/search?area=2&room=master&bathroom=attached&furnishing=full&bed=queen&people=2&cooking=light&smoking=not_allowed&ownerStaying=no&advertiser=owner&photos=1', `/en/listings/${listingId(1)}`, `/en/listings/${listingId(2)}`, `/en/listings/${listingId(3)}`, '/my/mrt', '/en/account-deletion', '/en/my-data', `/my/my-data#${'a'.repeat(43)}`, 'http://localhost:3101/en/privacy', 'http://localhost:3101/my', 'http://localhost:3101/en/search', 'http://localhost:3101/my/help', 'http://localhost:3101/en/feedback?error=x', 'http://localhost:3101/my/feedback', 'http://localhost:3101/my/feedback?sent=1', 'http://localhost:3101/my/privacy', 'http://localhost:3101/en/terms', 'http://localhost:3101/my/terms', '/en/mrt/synthetic-harbourside']) {
    test(`no axe violations on ${path}`, async ({ watched: page }) => {
      await page.goto(path);
      await openAll(page);
      const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice']).analyze();
      expect(results.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(', ')}`)).toEqual([]);
    });
  }
});
