import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { AppLink as Link } from '@/components/AppLink';
import { CsrfField, describedBy, ErrorNotice, Field, NoPermission, PageHeader, Typed } from '@/components/ui';
import type { MasterAmenities, MasterAmenity, MasterArea, MasterLine, MasterLocation, MasterStation } from '@/lib/api/types';
import { keptBox, type KeptForm, keptField, keptRevision } from '@/lib/kept';
import { isMasterKind, MASTER_ID } from '@/lib/master-data';
import { adminGet, currentAdmin, takeKept } from '@/lib/server/session';
import { common, masterText, nav } from '@/lib/strings';

export const metadata: Metadata = { title: nav.masterData };

type Props = { params: Promise<{ kind: string; id: string }> };

function Text({ kept, id, label, value: stored, hint, required = true, lang, pattern, maxLength = 120, inputMode }: {
  kept: KeptForm | null; id: string; label: string; value?: string | number | null; hint?: string; required?: boolean; lang?: string; pattern?: string; maxLength?: number; inputMode?: 'decimal' | 'numeric';
}) {
  const { value, typed } = keptField(kept, id, stored);
  return (
    <Field id={id} label={label} hint={hint} required={required} typed={typed}>
      <input id={id} name={id} type="text" defaultValue={value} required={required} lang={lang} pattern={pattern} maxLength={maxLength} inputMode={inputMode} autoComplete="off" aria-describedby={describedBy(id, hint, typed)} />
    </Field>
  );
}

function DateInput({ kept, id, label, value: stored, hint, required = false }: { kept: KeptForm | null; id: string; label: string; value?: string | null; hint: string; required?: boolean }) {
  const { value, typed } = keptField(kept, id, stored);
  return (
    <Field id={id} label={label} hint={hint} required={required} typed={typed}>
      <input id={id} name={id} type="date" defaultValue={value} required={required} aria-describedby={describedBy(id, hint, typed)} />
    </Field>
  );
}

function Select({ kept, id, label, value: stored, options, empty, hint, required = true }: {
  kept: KeptForm | null; id: string; label: string; value?: string | null; options: [string, string][]; empty?: string; hint?: string; required?: boolean;
}) {
  const { value, typed } = keptField(kept, id, stored);
  const said = typed && (options.find(([code]) => code === typed)?.[1] ?? typed);
  return (
    <Field id={id} label={label} hint={hint} required={required} typed={said}>
      <select id={id} name={id} defaultValue={value} required={required} aria-describedby={describedBy(id, hint, said)}>
        <option value="" disabled={required}>
          {empty ?? common.chooseOne}
        </option>
        {options.map(([code, text]) => (
          <option key={code} value={code}>
            {text}
          </option>
        ))}
      </select>
    </Field>
  );
}

function Order({ value, kept }: { value?: number; kept: KeptForm | null }) {
  return <Text kept={kept} id="sortOrder" label={masterText.sortOrder} value={value} pattern="\d{1,6}" inputMode="numeric" maxLength={6} />;
}

function StationFields({ station, lines, kept }: { station: MasterStation | null; lines: MasterLine[]; kept: KeptForm | null }) {
  // The current lines and two empty rows (a new station gets three); never fewer than the refused form had.
  const current = station?.lines ?? [null];
  const count = Math.min(12, Math.max(current.length + 2, Number(kept?.values.lineRows) || 0));
  const rows = Array.from({ length: count }, (_, i) => current[i] ?? null);
  const existing = kept && !kept.conflict ? (kept.values.existingRows ?? '0') : (station?.lines.length ?? 0);
  return (
    <>
      <Text kept={kept} id="latitude" label={masterText.latitude} hint={masterText.latitudeHint} value={station?.latitude} inputMode="decimal" maxLength={16} />
      <Text kept={kept} id="longitude" label={masterText.longitude} hint={masterText.longitudeHint} value={station?.longitude} inputMode="decimal" maxLength={16} />
      <DateInput kept={kept} id="openedOn" label={masterText.openedOn} hint={masterText.openedOnHint} value={station?.openedOn} required />
      <DateInput kept={kept} id="closedOn" label={masterText.closedOn} hint={masterText.closedOnHint} value={station?.closedOn} />
      <fieldset aria-describedby="lines-hint">
        <legend>{masterText.linesLegend}</legend>
        <p className="hint" id="lines-hint">
          {masterText.linesHint}
        </p>
        <input type="hidden" name="lineRows" value={rows.length} />
        <input type="hidden" name="existingRows" value={existing} />
        {rows.map((row, i) => (
          <div key={row?.lineCode ?? `new${i}`} className="columns">
            <Select kept={kept} id={`line${i}`} label={masterText.rowLine(i + 1)} value={row?.lineCode} options={lines.map((l) => [l.code, `${l.code} · ${l.name.en}`])} empty={masterText.noLine} required={false} />
            <Text kept={kept} id={`code${i}`} label={masterText.rowCode(i + 1)} value={row?.stationCode} required={false} maxLength={5} />
            <Text kept={kept} id={`sequence${i}`} label={masterText.rowSequence(i + 1)} value={row?.sequence} required={false} pattern="\d{1,6}" inputMode="numeric" maxLength={6} />
          </div>
        ))}
      </fieldset>
    </>
  );
}

/** Adds (`new`) or edits one record of master data. */
export default async function MasterDataEditPage({ params }: Props) {
  const { kind, id } = await params;
  if (!isMasterKind(kind) || !MASTER_ID.test(id)) {
    notFound();
  }

  const { session, me } = await currentAdmin();
  if (!me.permissions.includes('masterdata.manage')) {
    return <NoPermission />;
  }

  let location: MasterLocation = { lines: [], stations: [], areas: [] };
  let reference: MasterAmenities = { categories: [], amenities: [] };
  try {
    if (kind === 'amenities') {
      reference = await adminGet<MasterAmenities>('/admin/v1/master-data/amenities');
    } else {
      location = await adminGet<MasterLocation>('/admin/v1/master-data/location');
    }
  } catch (error) {
    return <ErrorNotice error={error} />;
  }

  const creating = id === 'new';
  const records: (MasterStation | MasterLine | MasterArea | MasterAmenity)[] = kind === 'amenities' ? reference.amenities : location[kind];
  const record = creating ? null : (records.find((r) => r.id === Number(id)) ?? null);
  if (!creating && !record) {
    notFound();
  }

  const line = kind === 'lines' ? (record as MasterLine | null) : null;
  const area = kind === 'areas' ? (record as MasterArea | null) : null;
  const amenity = kind === 'amenities' ? (record as MasterAmenity | null) : null;
  const one = masterText.one[kind] ?? kind;
  const action = `/master-data/${kind}/${id}/save`;
  const kept = await takeKept(action);
  const active = keptBox(kept, 'isActive', amenity?.isActive ?? true);
  const activeSaid = active.typed === null ? null : active.typed ? common.ticked : common.notTicked;
  return (
    <>
      <PageHeader title={record?.name.en ?? masterText.addTitle(one)}>
        {record ? <p className="mono">{'code' in record ? record.code : record.key}</p> : null}
      </PageHeader>
      <form method="post" action={action} className="decision panel">
        <CsrfField token={session.csrfToken} />
        {record ? <input type="hidden" name="revision" value={keptRevision(kept, record.revision)} /> : null}
        {creating && kind === 'lines' ? <Text kept={kept} id="key" label={masterText.lineCode} hint={masterText.lineCodeHint} pattern="[A-Za-z]{2,4}" maxLength={4} /> : null}
        {creating && kind !== 'lines' ? (
          <Text kept={kept} id="key" label={masterText.key} hint={kind === 'amenities' ? masterText.amenityKeyHint : masterText.keyHint} pattern={kind === 'amenities' ? '[a-z][a-z0-9_]{1,39}' : '[A-Za-z0-9][A-Za-z0-9\\-]{0,38}[A-Za-z0-9]'} maxLength={40} />
        ) : null}
        <Text kept={kept} id="nameEn" label={masterText.nameEn} value={record?.name.en} lang="en" />
        <Text kept={kept} id="nameMy" label={masterText.nameMy} hint={masterText.nameMyHint} value={record?.name.my} lang="my" required={false} />
        {kind === 'stations' ? <StationFields kept={kept} station={record as MasterStation | null} lines={location.lines} /> : null}
        {kind === 'lines' ? (
          <>
            <Select kept={kept} id="transportType" label={masterText.transportType} value={line?.transportType} options={Object.entries(masterText.transportTypes)} />
            <Text kept={kept} id="colour" label={masterText.colour} hint={masterText.colourHint} value={line?.colour} pattern="#[0-9A-Fa-f]{6}" maxLength={7} />
            <Order kept={kept} value={line?.sortOrder} />
          </>
        ) : null}
        {kind === 'areas' ? (
          <>
            {creating ? <Select kept={kept} id="type" label={masterText.areaType} options={Object.entries(masterText.areaTypes)} /> : null}
            <Select kept={kept} id="parentKey" label={masterText.parent} hint={masterText.parentHint} value={area?.parentKey} empty={masterText.noParent} required={false}
              options={location.areas.filter((a) => a.id !== area?.id && a.type !== 'district').map((a) => [a.key, `${a.name.en} (${masterText.areaTypes[a.type] ?? a.type})`])} />
          </>
        ) : null}
        {kind === 'amenities' ? (
          <>
            <Select kept={kept} id="categoryKey" label={masterText.category} value={amenity?.categoryKey} options={reference.categories.map((c) => [c.key, c.name.en])} />
            <Order kept={kept} value={amenity?.sortOrder} />
            <div className="field checkbox">
              <input id="isActive" name="isActive" type="checkbox" value="yes" defaultChecked={active.checked} aria-describedby={describedBy('isActive', 'hint', activeSaid)} />
              <label htmlFor="isActive">{masterText.isActive}</label>
            </div>
            <p className="hint" id="isActive-hint">
              {masterText.isActiveHint}
            </p>
            <Typed id="isActive" text={activeSaid} />
          </>
        ) : null}
        <div className="actions">
          <button type="submit">{masterText.save}</button>
          <Link href={`/master-data/${kind}`}>{common.back}</Link>
        </div>
      </form>
    </>
  );
}
