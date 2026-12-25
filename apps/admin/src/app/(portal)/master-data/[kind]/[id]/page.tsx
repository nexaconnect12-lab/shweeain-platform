import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { AppLink as Link } from '@/components/AppLink';
import { CsrfField, ErrorNotice, Field, NoPermission, PageHeader } from '@/components/ui';
import type { MasterAmenities, MasterAmenity, MasterArea, MasterLine, MasterLocation, MasterStation } from '@/lib/api/types';
import { isMasterKind, MASTER_ID } from '@/lib/master-data';
import { adminGet, currentAdmin } from '@/lib/server/session';
import { common, masterText, nav } from '@/lib/strings';

export const metadata: Metadata = { title: nav.masterData };

type Props = { params: Promise<{ kind: string; id: string }> };

function Text({ id, label, value, hint, required = true, lang, pattern, maxLength = 120, inputMode }: {
  id: string; label: string; value?: string | number | null; hint?: string; required?: boolean; lang?: string; pattern?: string; maxLength?: number; inputMode?: 'decimal' | 'numeric';
}) {
  return (
    <Field id={id} label={label} hint={hint} required={required}>
      <input id={id} name={id} type="text" defaultValue={value ?? ''} required={required} lang={lang} pattern={pattern} maxLength={maxLength} inputMode={inputMode} autoComplete="off" aria-describedby={hint ? `${id}-hint` : undefined} />
    </Field>
  );
}

function DateInput({ id, label, value, hint, required = false }: { id: string; label: string; value?: string | null; hint: string; required?: boolean }) {
  return (
    <Field id={id} label={label} hint={hint} required={required}>
      <input id={id} name={id} type="date" defaultValue={value ?? ''} required={required} aria-describedby={`${id}-hint`} />
    </Field>
  );
}

function Select({ id, label, value, options, empty, hint, required = true }: {
  id: string; label: string; value?: string | null; options: [string, string][]; empty?: string; hint?: string; required?: boolean;
}) {
  return (
    <Field id={id} label={label} hint={hint} required={required}>
      <select id={id} name={id} defaultValue={value ?? ''} required={required} aria-describedby={hint ? `${id}-hint` : undefined}>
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

function Order({ value }: { value?: number }) {
  return <Text id="sortOrder" label={masterText.sortOrder} value={value} pattern="\d{1,6}" inputMode="numeric" maxLength={6} />;
}

function StationFields({ station, lines }: { station: MasterStation | null; lines: MasterLine[] }) {
  // The current lines and two empty rows (a new station gets three).
  const rows = [...(station?.lines ?? [null]), null, null].slice(0, 12);
  return (
    <>
      <Text id="latitude" label={masterText.latitude} hint={masterText.latitudeHint} value={station?.latitude} inputMode="decimal" maxLength={16} />
      <Text id="longitude" label={masterText.longitude} hint={masterText.longitudeHint} value={station?.longitude} inputMode="decimal" maxLength={16} />
      <DateInput id="openedOn" label={masterText.openedOn} hint={masterText.openedOnHint} value={station?.openedOn} required />
      <DateInput id="closedOn" label={masterText.closedOn} hint={masterText.closedOnHint} value={station?.closedOn} />
      <fieldset aria-describedby="lines-hint">
        <legend>{masterText.linesLegend}</legend>
        <p className="hint" id="lines-hint">
          {masterText.linesHint}
        </p>
        <input type="hidden" name="lineRows" value={rows.length} />
        <input type="hidden" name="existingRows" value={station?.lines.length ?? 0} />
        {rows.map((row, i) => (
          <div key={row?.lineCode ?? `new${i}`} className="columns">
            <Select id={`line${i}`} label={masterText.rowLine(i + 1)} value={row?.lineCode} options={lines.map((l) => [l.code, `${l.code} · ${l.name.en}`])} empty={masterText.noLine} required={false} />
            <Text id={`code${i}`} label={masterText.rowCode(i + 1)} value={row?.stationCode} required={false} maxLength={5} />
            <Text id={`sequence${i}`} label={masterText.rowSequence(i + 1)} value={row?.sequence} required={false} pattern="\d{1,6}" inputMode="numeric" maxLength={6} />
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
  return (
    <>
      <PageHeader title={record?.name.en ?? masterText.addTitle(one)}>
        {record ? <p className="mono">{'code' in record ? record.code : record.key}</p> : null}
      </PageHeader>
      <form method="post" action={`/master-data/${kind}/${id}/save`} className="decision panel">
        <CsrfField token={session.csrfToken} />
        {record ? <input type="hidden" name="revision" value={record.revision} /> : null}
        {creating && kind === 'lines' ? <Text id="key" label={masterText.lineCode} hint={masterText.lineCodeHint} pattern="[A-Za-z]{2,4}" maxLength={4} /> : null}
        {creating && kind !== 'lines' ? (
          <Text id="key" label={masterText.key} hint={kind === 'amenities' ? masterText.amenityKeyHint : masterText.keyHint} pattern={kind === 'amenities' ? '[a-z][a-z0-9_]{1,39}' : '[A-Za-z0-9][A-Za-z0-9\\-]{0,38}[A-Za-z0-9]'} maxLength={40} />
        ) : null}
        <Text id="nameEn" label={masterText.nameEn} value={record?.name.en} lang="en" />
        <Text id="nameMy" label={masterText.nameMy} hint={masterText.nameMyHint} value={record?.name.my} lang="my" required={false} />
        {kind === 'stations' ? <StationFields station={record as MasterStation | null} lines={location.lines} /> : null}
        {kind === 'lines' ? (
          <>
            <Select id="transportType" label={masterText.transportType} value={line?.transportType} options={Object.entries(masterText.transportTypes)} />
            <Text id="colour" label={masterText.colour} hint={masterText.colourHint} value={line?.colour} pattern="#[0-9A-Fa-f]{6}" maxLength={7} />
            <Order value={line?.sortOrder} />
          </>
        ) : null}
        {kind === 'areas' ? (
          <>
            {creating ? <Select id="type" label={masterText.areaType} options={Object.entries(masterText.areaTypes)} /> : null}
            <Select id="parentKey" label={masterText.parent} hint={masterText.parentHint} value={area?.parentKey} empty={masterText.noParent} required={false}
              options={location.areas.filter((a) => a.id !== area?.id && a.type !== 'district').map((a) => [a.key, `${a.name.en} (${masterText.areaTypes[a.type] ?? a.type})`])} />
          </>
        ) : null}
        {kind === 'amenities' ? (
          <>
            <Select id="categoryKey" label={masterText.category} value={amenity?.categoryKey} options={reference.categories.map((c) => [c.key, c.name.en])} />
            <Order value={amenity?.sortOrder} />
            <div className="field checkbox">
              <input id="isActive" name="isActive" type="checkbox" value="yes" defaultChecked={amenity?.isActive ?? true} aria-describedby="isActive-hint" />
              <label htmlFor="isActive">{masterText.isActive}</label>
            </div>
            <p className="hint" id="isActive-hint">
              {masterText.isActiveHint}
            </p>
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
