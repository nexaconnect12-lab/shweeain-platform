import type { Lang } from '@/lib/languages';
import { sharedEn, sharedMy } from './shared';

// Website-only strings. The Myanmar text is a draft awaiting native-speaker review (K-61, D-20).
const webEn = {
  siteTagline: 'Rooms and shared rooms near MRT in Singapore',
  homeIntro: 'Search rooms by MRT station. Every price says what it covers.',
  homeBrowseMrt: 'Browse by MRT station',
  homeInterchanges: 'Interchange stations',
  homeAllStations: 'All stations',
  navSearch: 'Search rooms',
  navMrt: 'MRT stations',
  navLanguageOther: 'မြန်မာ',
  skipToContent: 'Skip to main content',
  formStation: 'MRT station',
  formStationAny: 'Any station',
  formDistance: 'Distance from the station',
  formBasis: 'What the price covers',
  formAny: 'Any',
  formMaxPrice: 'Maximum monthly price (S$)',
  formMinPrice: 'Minimum monthly price (S$)',
  formPriceNeedsBasis: 'Choose what the price covers to set a price range.',
  formSearch: 'Search',
  searchHeading: 'Rooms for rent',
  searchHeadingNear: 'Rooms near {station}',
  searchMore: 'More rooms',
  searchFirstPage: 'Back to the first page',
  mrtIndexTitle: 'Rooms near MRT and LRT stations',
  mrtIndexIntro: 'Choose a station to see rooms within {km} km (straight-line distance).',
  mrtStationTitle: 'Rooms for rent near {station} {kind}',
  mrtStationIntro: 'Rooms and shared rooms within {km} km of {station} (straight-line distance), nearest first.',
  mrtSeeAll: 'Search all rooms near {station}',
  mrtNoRooms: 'There are no rooms near {station} right now.',
  mrtLines: 'Lines',
  mrtInterchange: 'Interchange',
  mrtStationCodes: 'Station codes',
  metaHomeTitle: 'ShweEain – rooms near MRT in Singapore',
  metaHomeDescription: 'Rooms and shared rooms for the Myanmar community in Singapore, searchable by MRT station, with clear prices.',
  metaSearchTitle: 'Search rooms',
  metaMrtIndexDescription: 'Find rooms for rent near every MRT and LRT station in Singapore.',
  metaStationDescription: 'Rooms and shared rooms for rent near {station} {kind} station in Singapore, with clear monthly prices.',
  metaListingDescription: '{price} a month ({basis}). {arrangement}, {property}. Available from {date}.',
  shareCopied: 'Link copied',
  notFoundTitle: 'Page not found',
  notFoundMessage: 'The page you asked for does not exist.',
  listingMissingMessage: 'This room may have been rented or removed, or it is not public.',
  goHome: 'Go to the home page',
  errorNotConfigured: 'The website is not connected to the ShweEain service yet.',
  footerAbout: 'ShweEain is a room marketplace for the Myanmar community in Singapore.',
  footerApp: 'Contact advertisers in the ShweEain app.',
  priceBasisLabel: 'Price covers: {basis}',
  listingAvailable: 'Available from {date}',
  breadcrumbHome: 'Home',
};

const webMy: Record<keyof typeof webEn, string> = {
  siteTagline: 'စင်ကာပူရှိ MRT အနီး အခန်းနှင့် အတူနေအခန်းများ',
  homeIntro: 'MRT ဘူတာအလိုက် အခန်းရှာပါ။ ဈေးနှုန်းတိုင်းတွင် ဘာပါဝင်သည်ကို ဖော်ပြထားပါသည်။',
  homeBrowseMrt: 'MRT ဘူတာအလိုက် ကြည့်ရန်',
  homeInterchanges: 'လိုင်းပြောင်းဘူတာများ',
  homeAllStations: 'ဘူတာအားလုံး',
  navSearch: 'အခန်းရှာရန်',
  navMrt: 'MRT ဘူတာများ',
  navLanguageOther: 'English',
  skipToContent: 'အဓိက အကြောင်းအရာသို့ ကျော်ရန်',
  formStation: 'MRT ဘူတာ',
  formStationAny: 'ဘူတာ မရွေး',
  formDistance: 'ဘူတာမှ အကွာအဝေး',
  formBasis: 'ဈေးနှုန်းတွင် ပါဝင်သည်',
  formAny: 'မရွေး',
  formMaxPrice: 'လစဉ် အများဆုံး ဈေးနှုန်း (S$)',
  formMinPrice: 'လစဉ် အနည်းဆုံး ဈေးနှုန်း (S$)',
  formPriceNeedsBasis: 'ဈေးနှုန်း အပိုင်းအခြား သတ်မှတ်ရန် ဈေးနှုန်းတွင် ဘာပါဝင်သည်ကို ရွေးပါ။',
  formSearch: 'ရှာရန်',
  searchHeading: 'ငှားရန် အခန်းများ',
  searchHeadingNear: '{station} အနီးရှိ အခန်းများ',
  searchMore: 'နောက်ထပ် အခန်းများ',
  searchFirstPage: 'ပထမ စာမျက်နှာသို့ ပြန်သွားရန်',
  mrtIndexTitle: 'MRT နှင့် LRT ဘူတာများအနီးရှိ အခန်းများ',
  mrtIndexIntro: '{km} ကီလိုမီတာအတွင်း (မျဉ်းဖြောင့် အကွာအဝေး) ရှိ အခန်းများကို ကြည့်ရန် ဘူတာတစ်ခု ရွေးပါ။',
  mrtStationTitle: '{station} {kind} အနီး ငှားရန် အခန်းများ',
  mrtStationIntro: '{station} မှ {km} ကီလိုမီတာအတွင်း (မျဉ်းဖြောင့် အကွာအဝေး) ရှိ အခန်းနှင့် အတူနေအခန်းများ၊ အနီးဆုံးမှ စတင်ပြသည်။',
  mrtSeeAll: '{station} အနီးရှိ အခန်းအားလုံး ရှာရန်',
  mrtNoRooms: 'ယခု {station} အနီးတွင် အခန်း မရှိသေးပါ။',
  mrtLines: 'လိုင်းများ',
  mrtInterchange: 'လိုင်းပြောင်းဘူတာ',
  mrtStationCodes: 'ဘူတာ ကုဒ်များ',
  metaHomeTitle: 'ရွှေအိမ် – စင်ကာပူရှိ MRT အနီး အခန်းများ',
  metaHomeDescription: 'စင်ကာပူရှိ မြန်မာအသိုင်းအဝိုင်းအတွက် အခန်းနှင့် အတူနေအခန်းများ၊ MRT ဘူတာအလိုက် ရှာနိုင်ပြီး ဈေးနှုန်း ရှင်းလင်းသည်။',
  metaSearchTitle: 'အခန်းရှာရန်',
  metaMrtIndexDescription: 'စင်ကာပူရှိ MRT နှင့် LRT ဘူတာတိုင်းအနီး ငှားရန် အခန်းများကို ရှာပါ။',
  metaStationDescription: 'စင်ကာပူ {station} {kind} ဘူတာအနီး ငှားရန် အခန်းနှင့် အတူနေအခန်းများ၊ လစဉ် ဈေးနှုန်း ရှင်းလင်းသည်။',
  metaListingDescription: 'တစ်လလျှင် {price} ({basis})။ {arrangement}၊ {property}။ {date} မှ စတင်ငှားနိုင်သည်။',
  shareCopied: 'လင့်ခ် ကူးယူပြီး',
  notFoundTitle: 'စာမျက်နှာ မတွေ့ပါ',
  notFoundMessage: 'သင်တောင်းဆိုသော စာမျက်နှာ မရှိပါ။',
  listingMissingMessage: 'ဤအခန်းကို ငှားပြီး သို့မဟုတ် ဖယ်ရှားပြီး ဖြစ်နိုင်သည်၊ သို့မဟုတ် အများမြင်ရန် မဟုတ်ပါ။',
  goHome: 'ပင်မစာမျက်နှာသို့ သွားရန်',
  errorNotConfigured: 'ဝက်ဘ်ဆိုက်ကို ရွှေအိမ် ဝန်ဆောင်မှုနှင့် မချိတ်ဆက်ရသေးပါ။',
  footerAbout: 'ရွှေအိမ်သည် စင်ကာပူရှိ မြန်မာအသိုင်းအဝိုင်းအတွက် အခန်းငှားဈေးကွက် ဖြစ်ပါသည်။',
  footerApp: 'ကြော်ငြာရှင်များကို ရွှေအိမ် အက်ပ်တွင် ဆက်သွယ်ပါ။',
  priceBasisLabel: 'ဈေးနှုန်းတွင် ပါဝင်သည် - {basis}',
  listingAvailable: '{date} မှ စတင်ငှားနိုင်သည်',
  breadcrumbHome: 'ပင်မ',
};

export const dictionaries = {
  en: { ...sharedEn, ...webEn },
  my: { ...sharedMy, ...webMy },
} satisfies Record<Lang, Record<string, string>>;

export type Dictionary = Record<keyof (typeof dictionaries)['en'], string>;
export type MessageKey = keyof Dictionary;

export function dictionary(lang: Lang): Dictionary {
  return dictionaries[lang];
}

/** Fills `{name}` placeholders. Values are plain text (React escapes them when rendered). */
export function format(template: string, values: Record<string, string | number> = {}): string {
  return template.replace(/\{(\w+)\}/g, (match, key: string) => (key in values ? String(values[key]) : match));
}
