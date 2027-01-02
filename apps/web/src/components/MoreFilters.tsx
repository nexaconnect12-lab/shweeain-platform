import type { ReactNode } from 'react';
import type { Dictionary } from '@/i18n/dictionary';
import * as L from '@/lib/labels';
import { ADVERTISER_TYPES, BATHROOMS, BEDS, COOKING, FURNISHING, GENDERS, HOUSE_RULES, MAX_PEOPLE, ROOM_TYPES, type WebSearch, YES_NO } from '@/lib/search-params';

/** The filters of the search page beyond the first fields, in groups that open and close. One in use starts open. */
export function MoreFilters({ d, search: s }: { d: Dictionary; search: WebSearch }) {
  const people = (name: string, label: string, value: number | null) => (
    <div className="field">
      <label htmlFor={name}>{label}</label>
      <select id={name} name={name} defaultValue={value ?? ''}>
        <option value="">{d.formAny}</option>
        {Array.from({ length: MAX_PEOPLE }, (_, i) => (
          <option key={i + 1} value={i + 1}>
            {i + 1}
          </option>
        ))}
      </select>
    </div>
  );
  return (
    <div>
      <p className="muted">{d.filtersUnknownNote}</p>
      <Group title={d.factRoomType} used={s.roomTypes.length > 0}>
        <Choices name="room" legend={d.factRoomType} hideLegend values={ROOM_TYPES} selected={s.roomTypes} label={(v) => L.roomType(d, v)} />
      </Group>
      <Group title={d.forGenderLabel} used={s.forGender !== null}>
        <div className="field">
          <label htmlFor="forGender" className="visually-hidden">
            {d.forGenderLabel}
          </label>
          <select id="forGender" name="forGender" defaultValue={s.forGender ?? ''} aria-describedby="forGender-hint">
            <option value="">{d.formAny}</option>
            {GENDERS.map((v) => (
              <option key={v} value={v}>
                {L.gender(d, v)}
              </option>
            ))}
          </select>
          <p id="forGender-hint" className="muted">
            {d.filterForGenderHint}
          </p>
        </div>
      </Group>
      <Group title={d.factBathroom} used={s.bathrooms.length > 0}>
        <Choices name="bathroom" legend={d.factBathroom} hideLegend values={BATHROOMS} selected={s.bathrooms} label={(v) => L.bathroom(d, v)} />
      </Group>
      <Group title={d.factFurnishing} used={s.furnishing.length > 0}>
        <Choices name="furnishing" legend={d.factFurnishing} hideLegend values={FURNISHING} selected={s.furnishing} label={(v) => L.furnishing(d, v)} />
      </Group>
      <Group title={d.factBed} used={s.beds.length > 0}>
        <Choices name="bed" legend={d.factBed} hideLegend values={BEDS} selected={s.beds} label={(v) => L.bed(d, v)} />
      </Group>
      <Group title={d.filterPeople} used={s.people !== null || s.sharing !== null || s.couplesWelcome}>
        <div className="field-row">
          {people('people', d.wantedPeopleLabel, s.people)}
          {people('sharing', d.wantedMaxSharingLabel, s.sharing)}
        </div>
        <div className="choices">
          <label>
            <input type="checkbox" name="couples" value="1" defaultChecked={s.couplesWelcome} />
            {d.filterCouples}
          </label>
        </div>
      </Group>
      <Group title={d.factCooking} used={s.cooking.length > 0}>
        <Choices name="cooking" legend={d.factCooking} hideLegend values={COOKING} selected={s.cooking} label={(v) => L.cooking(d, v)} />
      </Group>
      <Group title={d.detailRules} used={s.smoking.length + s.visitors.length + s.pets.length > 0 || s.ownerStaying !== null}>
        <Choices name="smoking" legend={d.factSmoking} values={HOUSE_RULES} selected={s.smoking} label={(v) => L.policy(d, v)} />
        <Choices name="visitors" legend={d.factVisitors} values={HOUSE_RULES} selected={s.visitors} label={(v) => L.policy(d, v)} />
        <Choices name="pets" legend={d.factPets} values={HOUSE_RULES} selected={s.pets} label={(v) => L.policy(d, v)} />
        <div className="field">
          <label htmlFor="ownerStaying">{d.factOwnerStaying}</label>
          <select id="ownerStaying" name="ownerStaying" defaultValue={s.ownerStaying ?? ''}>
            <option value="">{d.formAny}</option>
            {YES_NO.map((v) => (
              <option key={v} value={v}>
                {L.yesNo(d, v)}
              </option>
            ))}
          </select>
        </div>
      </Group>
      <Group title={d.filterAdvertiser} used={s.advertiserTypes.length > 0 || s.contactVerified || s.hasPhotos}>
        <Choices name="advertiser" legend={d.filterAdvertiser} hideLegend values={ADVERTISER_TYPES} selected={s.advertiserTypes} label={(v) => L.advertiserType(d, v)} />
        <div className="choices">
          {/* Offered again when numbers can be checked (D-09, K-79); until then only for links that already use it. */}
          {s.contactVerified && (
            <label>
              <input type="checkbox" name="verified" value="1" defaultChecked />
              {d.badgeContactVerified}
            </label>
          )}
          <label>
            <input type="checkbox" name="photos" value="1" defaultChecked={s.hasPhotos} />
            {d.filterHasPhotos}
          </label>
        </div>
      </Group>
    </div>
  );
}

function Group({ title, used, children }: { title: string; used: boolean; children: ReactNode }) {
  return (
    <details className="filter-group" open={used ? true : undefined}>
      <summary>{title}</summary>
      {children}
    </details>
  );
}

/** Tick boxes; a room with any ticked value fits. The legend is hidden where the group's title already says it. */
function Choices({ name, legend, hideLegend, values, selected, label }: {
  name: string;
  legend: string;
  hideLegend?: boolean;
  values: readonly string[];
  selected: string[];
  label: (value: string) => string | null;
}) {
  return (
    <fieldset className="choices">
      <legend className={hideLegend ? 'visually-hidden' : undefined}>{legend}</legend>
      {values.map((v) => (
        <label key={v}>
          <input type="checkbox" name={name} value={v} defaultChecked={selected.includes(v)} />
          {label(v)}
        </label>
      ))}
    </fieldset>
  );
}
