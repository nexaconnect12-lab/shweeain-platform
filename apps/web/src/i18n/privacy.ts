import type { Lang } from '@/lib/languages';

// The privacy notice (docs/store/PRIVACY_NOTICE_DRAFT.md), English approved by the owner 2026-12-26 (the rows
// advertiser… and accepted… in both languages 2026-12-27); not checked by a
// lawyer yet (C-06). The Myanmar text is a draft awaiting native-speaker review (D-20). The periods are those of
// Core.Api's appsettings.json and scripts/backup: change both together.
// scripts/myanmar-review.mjs reads the two objects: plain strings only.

/** The day this wording became valid (Singapore). Change it with every change of meaning. */
export const PRIVACY_VALID_FROM = '2027-01-02';

const privacyEn = {
  title: 'Privacy notice',
  meta: 'Which data TohEain collects and why, who receives it, how long it is kept, and your rights.',
  valid: 'Valid from {date}',
  who: 'TohEain is run by {name}, Singapore. Questions, or requests about your data:',
  collectTitle: 'What we collect and why',
  accountName: 'Name, email address, password (stored only in scrambled form), language',
  accountText: 'Your account and sign-in.',
  adsName: 'Ads: postal code, unit number, room details, price, photos',
  adsText:
    'To show your ad. To find the address, our server sends the postal code, without your name or account, to OneMap of the Singapore Land Authority. The unit number is stored encrypted and never shown. Location and camera details are removed from photos.',
  advertiserName: 'If you post rooms: whether you are the owner, main tenant or property agent, and the CEA number of an agent',
  advertiserText: 'To show it on your ads.',
  postalName: 'A postal code, if you search near one',
  postalText:
    'To find rooms near it. If our server does not know the code yet, it asks OneMap, without anything about you. We do not record who searched for it, unless you save the search.',
  acceptedName: 'Your acceptance of the terms of use and of the advertiser declarations: which version, and when',
  acceptedText: 'To know that you agreed to them, and to ask you again when they change.',
  contactName: 'Phone number or other contact, if you add it',
  contactText: 'People who are signed in can ask to see it on your ads, if you allow it. We record who opened it.',
  requestsName: 'Room and roommate requests, including habits you choose to state',
  requestsText: 'To show your request to others.',
  messagesName: 'Messages in the app',
  messagesText: 'To deliver them. A program on our server checks each message for offensive words and does not send one that has them; no person reads it for this, and nothing is noted. Staff see messages only when someone reports a conversation, then also what was edited or deleted.',
  savedName: 'Saved rooms and searches, blocked people, notices',
  savedText: 'To provide these functions.',
  pushName: 'A random number of your app installation, if you allow phone notifications',
  pushText: 'To send notifications to your phone. We delete it when you sign out.',
  reportsName: 'Reports and staff decisions',
  reportsText: 'To keep people safe.',
  feedbackName: 'Feedback you send on the website: your message, and a screenshot and email address if you add them',
  feedbackText: 'To improve TohEain and to answer you. Only our staff see it. Location and other hidden details are removed from the screenshot.',
  errorsName: 'If the app fails: where in the program it happened, on which kind of page, the app version, and Android or iPhone',
  errorsText: 'To find and repair errors. We do not keep who it was or anything you typed.',
  internetName: 'Internet address and times of sign-ins and requests',
  internetText: 'Security and limits against misuse.',
  notCollected: "We count searches without knowing who made them. We do not read your device's location, contacts or files, show third-party ads, or sell data.",
  receiveTitle: 'Who receives it',
  receivePublic: 'Anyone can see published ads and requests.',
  receiveCompanies:
    'Companies that work for us: DigitalOcean (our server, in Singapore); Resend (sends confirmation and password emails; keeps your email address and these messages for 30 days in the United States); Cloudflare and our mailbox provider (pass on what you write to our support address); Google (Firebase, passes notifications to your phone if you allow them, also through servers outside Singapore: it receives the random number, the short text, such as the title, price and nearest MRT of an ad, the address of the ad\'s picture, and the beginning of a message you receive, unless you turn that off in the app under "Notifications"; never who wrote it); Apple, if you use an iPhone (passes the same notifications on to it, also through servers outside Singapore).',
  receiveGoogle:
    'If you choose "Sign in with Google": Google gives us your name, your email address and your account number there, and Google knows that you sign in to TohEain. We never see your Google password, and we send Google nothing about what you do here.',
  receiveApple:
    'If you choose "Sign in with Apple": Apple gives us your name, your email address (or a forwarding address, if you hide yours) and your account number there, and Apple knows that you sign in to TohEain. If you hide your address, our emails reach you through Apple. We never see your Apple password, and we send Apple nothing about what you do here. Apple also gives us a key for your sign-in. We keep it with your account for one purpose: when your account here is deleted, we use it to end the sign-in at Apple. You can also remove TohEain yourself in the settings of your Apple account, under "Sign in with Apple".',
  receiveWhatsApp:
    'If you confirm a WhatsApp number: you send us a WhatsApp message, so Meta (WhatsApp), also with servers outside Singapore, knows that this number wrote to TohEain. We use the number and the code in the message to confirm your contact and do not keep the message. If you tap WhatsApp in an ad, you leave TohEain, and the advertiser sees your number.',
  receiveMaps:
    'The maps in the app come from OneMap (Singapore Land Authority). When you look at one, OneMap receives your internet address and which part of the map you see, but not who you are, which ad you look at or where you are.',
  receiveAuthorities: 'Authorities, when the law requires it.',
  keepTitle: 'How long we keep it',
  keepAccountName: 'Account, with the record of what you accepted',
  keepAccount: 'Until you delete it. It is erased {days} days after your request, at the latest after {max}.',
  keepUnconfirmedName: 'Registration with an email address that nobody confirmed',
  keepUnconfirmed: '7 days',
  keepDraftsName: 'Drafts',
  keepDrafts: '60 days',
  keepAdsName: 'Ads and requests',
  keepAds: 'One year after they ended, 90 days after you deleted them',
  keepMessagesName: 'Messages, and the record of who opened a contact',
  keepMessages: 'One year (messages, also edited and deleted ones: after the last message of the conversation)',
  keepNoticesName: 'Notices in the app',
  keepNotices: '90 days',
  keepReportsName: 'Reports with the reported content',
  keepReports: 'Two years after the case is closed',
  keepFeedbackName: 'Feedback from the website, with the screenshot',
  keepFeedback: '180 days',
  keepErrorsName: 'Errors of the app',
  keepErrors: '90 days after the error last happened',
  keepSuspendedName: 'Suspended accounts: record, and a scrambled code of the email address',
  keepSuspended: 'Two years',
  keepLogName: 'Security log of account actions (account number, no name)',
  keepLog: 'Seven years',
  keepBackupsName: 'Backups',
  keepBackups: 'Up to 14 days',
  rightsTitle: 'Your rights',
  rightsApp: 'In the app you can correct your details, download your data and delete your account.',
  rightsDelete: 'How to delete your account',
  rightsWrite: 'You can also write to us, for example to withdraw a consent. If you are not satisfied, you can contact the Personal Data Protection Commission:',
  ageTitle: 'Age',
  age: 'TohEain is for people aged 18 and over.',
  changesTitle: 'Changes',
  changes: 'We publish changes here and tell you in the app about important ones.',
};

export type PrivacyTexts = typeof privacyEn;

const privacyMy: PrivacyTexts = {
  title: 'ကိုယ်ရေးအချက်အလက် မူဝါဒ',
  meta: 'တို့အိမ်က မည်သည့်အချက်အလက်များကို ဘာကြောင့် စုဆောင်းသည်၊ မည်သူက ရရှိသည်၊ မည်မျှကြာ သိမ်းထားသည်နှင့် သင့်အခွင့်အရေးများ။',
  valid: '{date} မှ စတင် အသက်ဝင်သည်',
  who: 'တို့အိမ်ကို စင်ကာပူရှိ {name} က လုပ်ကိုင်သည်။ မေးခွန်းများ သို့မဟုတ် သင့်အချက်အလက်များနှင့် ပတ်သက်သော တောင်းဆိုချက်များ ပေးပို့ရန် -',
  collectTitle: 'ဘာတွေကို ဘာကြောင့် စုဆောင်းသနည်း',
  accountName: 'အမည်၊ အီးမေးလ်လိပ်စာ၊ စကားဝှက် (ပြန်ဖတ်၍မရသော ကုဒ်အဖြစ်သာ သိမ်းသည်)၊ ဘာသာစကား',
  accountText: 'သင့်အကောင့်နှင့် အကောင့်ဝင်ရန်အတွက်။',
  adsName: 'ကြော်ငြာများ - စာတိုက်ကုဒ်၊ အခန်းနံပါတ်၊ အခန်းအသေးစိတ်၊ ဈေးနှုန်း၊ ဓာတ်ပုံများ',
  adsText:
    'သင့်ကြော်ငြာကို ပြသရန်။ လိပ်စာကို ရှာရန် ကျွန်ုပ်တို့၏ ဆာဗာက စာတိုက်ကုဒ်ကို Singapore Land Authority ၏ OneMap သို့ ပို့သည်။ သင့်အမည်နှင့် အကောင့်ကို မပို့ပါ။ အခန်းနံပါတ်ကို ကုဒ်ဝှက်၍ သိမ်းထားပြီး မည်သည့်အခါမျှ မပြပါ။ ဓာတ်ပုံများမှ တည်နေရာနှင့် ကင်မရာ အချက်အလက်များကို ဖယ်ရှားသည်။',
  advertiserName: 'အခန်းကြော်ငြာ တင်ပါက - သင်သည် ပိုင်ရှင်၊ အဓိက အိမ်ငှား သို့မဟုတ် အိမ်ခြံမြေ အေးဂျင့် ဖြစ်ကြောင်းနှင့် အေးဂျင့်၏ CEA နံပါတ်',
  advertiserText: 'သင့်ကြော်ငြာများတွင် ဖော်ပြရန်။',
  postalName: 'စာတိုက်ကုဒ် (၎င်းအနီးတွင် အခန်းရှာပါက)',
  postalText:
    'အနီးရှိ အခန်းများကို ရှာပေးရန်။ ကျွန်ုပ်တို့၏ ဆာဗာတွင် မရှိသေးသော စာတိုက်ကုဒ်ဖြစ်ပါက သင့်အကြောင်း မည်သည့်အချက်မျှ မပါဘဲ OneMap ကို မေးမြန်းသည်။ သင်က ရှာဖွေမှုကို မသိမ်းထားလျှင် မည်သူ ရှာဖွေသည်ကို မှတ်တမ်းမတင်ပါ။',
  acceptedName: 'အသုံးပြုမှု စည်းကမ်းချက်များနှင့် ကြော်ငြာသူ၏ ထုတ်ပြန်ချက်များကို သင်သဘောတူထားသည့် မှတ်တမ်း - မည်သည့်ဗားရှင်းကို မည်သည့်အချိန်တွင်',
  acceptedText: 'သင်သဘောတူထားကြောင်း သိရန်နှင့် ပြောင်းလဲသည့်အခါ ထပ်မံမေးမြန်းရန်။',
  contactName: 'ဖုန်းနံပါတ် သို့မဟုတ် အခြား ဆက်သွယ်ရန်အချက်အလက် (သင်ထည့်ပါက)',
  contactText: 'သင်ခွင့်ပြုပါက အကောင့်ဝင်ထားသူများသည် သင့်ကြော်ငြာတွင် ၎င်းကို ကြည့်ရန် တောင်းဆိုနိုင်သည်။ မည်သူ ကြည့်ခဲ့သည်ကို မှတ်တမ်းတင်ထားသည်။',
  requestsName: 'အခန်းရှာနှင့် အခန်းဖော်ရှာ ကြော်ငြာများ၊ သင်ဖော်ပြရန် ရွေးထားသော နေထိုင်မှုအလေ့အထများ အပါအဝင်',
  requestsText: 'သင့်တောင်းဆိုချက်ကို အခြားသူများအား ပြသရန်။',
  messagesName: 'အက်ပ်ထဲရှိ မက်ဆေ့ချ်များ',
  messagesText: 'ပေးပို့ရန်။ ကျွန်ုပ်တို့ ဆာဗာရှိ ပရိုဂရမ်တစ်ခုက မက်ဆေ့ချ်တိုင်းတွင် ရိုင်းစိုင်းသော စကားလုံး ပါ မပါ စစ်ဆေးပြီး ပါနေပါက မပို့ပါ။ ဤစစ်ဆေးမှုအတွက် မည်သူမျှ ဖတ်ခြင်းမရှိပါ၊ မှတ်တမ်းလည်း မထားပါ။ တစ်စုံတစ်ယောက်က စကားပြောကို တိုင်ကြားမှသာ ဝန်ထမ်းများက မက်ဆေ့ချ်များကို မြင်ရသည်။ ထိုအခါ ပြင်ထားသည် သို့မဟုတ် ဖျက်ထားသည်များကိုလည်း မြင်ရသည်။',
  savedName: 'သိမ်းထားသော အခန်းနှင့် ရှာဖွေမှုများ၊ ပိတ်ထားသူများ၊ အသိပေးချက်များ',
  savedText: 'ဤလုပ်ဆောင်ချက်များကို ပေးရန်။',
  pushName: 'ဖုန်းအသိပေးချက်များကို ခွင့်ပြုပါက သင့်အက်ပ်၏ ကျပန်းနံပါတ်',
  pushText: 'သင့်ဖုန်းသို့ အသိပေးချက်များ ပို့ရန်။ အကောင့်မှ ထွက်သည့်အခါ ဖျက်သည်။',
  reportsName: 'တိုင်ကြားချက်များနှင့် ဝန်ထမ်းများ၏ ဆုံးဖြတ်ချက်များ',
  reportsText: 'အသုံးပြုသူများ ဘေးကင်းစေရန်။',
  feedbackName: 'ဝဘ်ဆိုက်တွင် သင်ပို့သော အကြံပြုချက်များ - သင့်စာ၊ သင်ထည့်ပါက မျက်နှာပြင်ဓာတ်ပုံနှင့် အီးမေးလ်လိပ်စာ',
  feedbackText: 'တို့အိမ်ကို ပိုကောင်းအောင် ပြုလုပ်ရန်နှင့် သင့်ကို အကြောင်းပြန်ရန်။ ကျွန်ုပ်တို့၏ ဝန်ထမ်းများသာ မြင်နိုင်သည်။ ဓာတ်ပုံမှ တည်နေရာနှင့် အခြား ဝှက်ထားသော အချက်အလက်များကို ဖယ်ရှားသည်။',
  errorsName: 'အက်ပ် ချို့ယွင်းပါက - ပရိုဂရမ်၏ မည်သည့်နေရာတွင် ဖြစ်သည်၊ မည်သည့်စာမျက်နှာအမျိုးအစားတွင် ဖြစ်သည်၊ အက်ပ်ဗားရှင်း၊ Android သို့မဟုတ် iPhone',
  errorsText: 'ချို့ယွင်းချက်များကို ရှာဖွေပြင်ဆင်ရန်။ မည်သူ့ဖုန်းဖြစ်သည်နှင့် သင်ရေးထားသောစာများကို မသိမ်းပါ။',
  internetName: 'အင်တာနက်လိပ်စာ (IP) နှင့် အကောင့်ဝင်ချိန်၊ တောင်းဆိုချိန်များ',
  internetText: 'လုံခြုံရေးနှင့် အလွဲသုံးမှုကို ကန့်သတ်ရန်။',
  notCollected:
    'မည်သူ ရှာဖွေသည်ကို မသိဘဲ ရှာဖွေမှု အရေအတွက်ကိုသာ ရေတွက်သည်။ သင့်ဖုန်း၏ တည်နေရာ၊ အဆက်အသွယ်စာရင်းနှင့် ဖိုင်များကို မဖတ်ပါ။ ပြင်ပကုမ္ပဏီများ၏ ကြော်ငြာကို မပြပါ။ အချက်အလက်များကို မရောင်းပါ။',
  receiveTitle: 'မည်သူက ရရှိသနည်း',
  receivePublic: 'တင်ထားသော ကြော်ငြာများနှင့် အခန်းရှာကြော်ငြာများကို မည်သူမဆို မြင်နိုင်သည်။',
  receiveCompanies:
    'ကျွန်ုပ်တို့အတွက် လုပ်ဆောင်ပေးသော ကုမ္ပဏီများ - DigitalOcean (စင်ကာပူရှိ ကျွန်ုပ်တို့၏ ဆာဗာ)၊ Resend (အတည်ပြုရန်နှင့် စကားဝှက် အီးမေးလ်များ ပို့သည်။ သင့်အီးမေးလ်လိပ်စာနှင့် ထိုအီးမေးလ်များကို အမေရိကန်တွင် ရက် 30 သိမ်းထားသည်)၊ Cloudflare နှင့် ကျွန်ုပ်တို့၏ အီးမေးလ်ဝန်ဆောင်မှု (အကူအညီလိပ်စာသို့ သင်ရေးသည်များကို လက်ဆင့်ကမ်းသည်)၊ Google (Firebase - သင်ခွင့်ပြုပါက အသိပေးချက်များကို စင်ကာပူပြင်ပရှိ ဆာဗာများမှတစ်ဆင့်လည်း သင့်ဖုန်းသို့ ပို့ပေးသည်။ ကျပန်းနံပါတ်၊ ကြော်ငြာ၏ ခေါင်းစဉ်၊ ဈေးနှုန်း၊ အနီးဆုံး MRT ကဲ့သို့ စာတို၊ ကြော်ငြာပုံ၏ လိပ်စာနှင့် သင်လက်ခံရရှိသော မက်ဆေ့ချ်၏ အစပိုင်းကို ရရှိသည်။ အက်ပ်၏ "အသိပေးချက်များ" တွင် မက်ဆေ့ချ်စာသား ပြခြင်းကို ပိတ်ထားပါက ထိုအစပိုင်းကို မပို့ပါ။ မည်သူ ရေးသည်ကို Google က မရရှိပါ)၊ Apple (iPhone သုံးပါက ထိုအသိပေးချက်များကို စင်ကာပူပြင်ပရှိ ဆာဗာများမှတစ်ဆင့်လည်း သင့်ဖုန်းသို့ လက်ဆင့်ကမ်းပေးသည်)။',
  receiveGoogle:
    '"Google ဖြင့် အကောင့်ဝင်မည်" ကို ရွေးပါက - Google က သင့်အမည်၊ အီးမေးလ်လိပ်စာနှင့် Google အကောင့်နံပါတ်ကို ကျွန်ုပ်တို့အား ပေးသည်။ သင် TohEain သို့ အကောင့်ဝင်သည်ကို Google က သိသည်။ သင့် Google စကားဝှက်ကို ကျွန်ုပ်တို့ မမြင်ရပါ။ ဤနေရာတွင် သင်လုပ်ဆောင်သည်များကို Google သို့ မပို့ပါ။',
  receiveApple:
    '"Apple ဖြင့် အကောင့်ဝင်မည်" ကို ရွေးပါက - Apple က သင့်အမည်၊ အီးမေးလ်လိပ်စာ (လိပ်စာကို ဝှက်ထားပါက တစ်ဆင့်ပို့ပေးသော လိပ်စာ) နှင့် Apple အကောင့်နံပါတ်ကို ကျွန်ုပ်တို့အား ပေးသည်။ သင် TohEain သို့ အကောင့်ဝင်သည်ကို Apple က သိသည်။ လိပ်စာကို ဝှက်ထားပါက ကျွန်ုပ်တို့၏ အီးမေးလ်များသည် Apple မှတစ်ဆင့် သင့်ထံ ရောက်ပါမည်။ သင့် Apple စကားဝှက်ကို ကျွန်ုပ်တို့ မမြင်ရပါ။ ဤနေရာတွင် သင်လုပ်ဆောင်သည်များကို Apple သို့ မပို့ပါ။ သင့်အကောင့်ဝင်ခြင်းအတွက် သော့တစ်ခုကိုလည်း Apple က ကျွန်ုပ်တို့အား ပေးသည်။ ၎င်းကို သင့်အကောင့်နှင့်အတူ သိမ်းထားပြီး ရည်ရွယ်ချက်တစ်ခုတည်းအတွက်သာ သုံးသည် - ဤနေရာရှိ သင့်အကောင့်ကို ဖျက်သည့်အခါ Apple ရှိ အကောင့်ဝင်ခြင်းကို အဆုံးသတ်ရန် ဖြစ်သည်။ သင့် Apple အကောင့် ဆက်တင်များရှိ "Sign in with Apple" အောက်တွင် TohEain ကို သင်ကိုယ်တိုင်လည်း ဖယ်ရှားနိုင်ပါသည်။',
  receiveWhatsApp:
    'WhatsApp နံပါတ်ကို အတည်ပြုပါက - သင်သည် ကျွန်ုပ်တို့ထံ WhatsApp မက်ဆေ့ချ် ပို့ရသဖြင့် စင်ကာပူပြင်ပတွင်လည်း ဆာဗာများရှိသော Meta (WhatsApp) က ဤနံပါတ်မှ TohEain သို့ စာပို့သည်ကို သိသည်။ သင့်ဆက်သွယ်ရန်နံပါတ်ကို အတည်ပြုရန် မက်ဆေ့ချ်ပါ နံပါတ်နှင့် ကုဒ်ကိုသာ အသုံးပြုပြီး မက်ဆေ့ချ်ကို မသိမ်းပါ။ ကြော်ငြာတွင် WhatsApp ကို နှိပ်ပါက သင်သည် TohEain မှ ထွက်သွားပြီး ကြော်ငြာရှင်က သင့်နံပါတ်ကို မြင်ရမည်။',
  receiveMaps:
    'အက်ပ်ထဲရှိ မြေပုံများကို OneMap (Singapore Land Authority) က ပေးသည်။ မြေပုံကို ကြည့်သည့်အခါ OneMap က သင့်အင်တာနက်လိပ်စာနှင့် သင်ကြည့်နေသော မြေပုံအပိုင်းကို ရရှိသည်။ သင် မည်သူဖြစ်သည်၊ မည်သည့်ကြော်ငြာကို ကြည့်နေသည်၊ သင် မည်သည့်နေရာတွင် ရှိသည်ကို မရရှိပါ။',
  receiveAuthorities: 'ဥပဒေက တောင်းဆိုသည့်အခါ အာဏာပိုင်များ။',
  keepTitle: 'မည်မျှကြာ သိမ်းထားသနည်း',
  keepAccountName: 'အကောင့်နှင့် သင်သဘောတူထားသည်များ၏ မှတ်တမ်း',
  keepAccount: 'သင်ဖျက်သည်အထိ။ သင်တောင်းဆိုပြီး {days} ရက်အကြာတွင် ဖျက်ပြီး အများဆုံး {max} ရက် ဖြစ်သည်။',
  keepUnconfirmedName: 'အီးမေးလ်လိပ်စာကို အတည်မပြုထားသော အကောင့်',
  keepUnconfirmed: '7 ရက်',
  keepDraftsName: 'မူကြမ်းများ',
  keepDrafts: 'ရက် 60',
  keepAdsName: 'ကြော်ငြာများနှင့် အခန်းရှာကြော်ငြာများ',
  keepAds: 'ပြီးဆုံးပြီးနောက် တစ်နှစ်၊ သင်ဖျက်ပြီးနောက် ရက် 90',
  keepMessagesName: 'မက်ဆေ့ချ်များနှင့် ဆက်သွယ်ရန်အချက်အလက်ကို မည်သူကြည့်ခဲ့သည့် မှတ်တမ်း',
  keepMessages: 'တစ်နှစ် (ပြင်ထားသော၊ ဖျက်ထားသော မက်ဆေ့ချ်များ အပါအဝင် မက်ဆေ့ချ်များ - စကားပြော၏ နောက်ဆုံးမက်ဆေ့ချ်ပြီးနောက်)',
  keepNoticesName: 'အက်ပ်ထဲရှိ အသိပေးချက်များ',
  keepNotices: 'ရက် 90',
  keepReportsName: 'တိုင်ကြားချက်များနှင့် တိုင်ကြားခံရသော အကြောင်းအရာ',
  keepReports: 'ကိစ္စ ပိတ်ပြီးနောက် နှစ်နှစ်',
  keepFeedbackName: 'ဝဘ်ဆိုက်မှ ပို့သော အကြံပြုချက်များနှင့် ပူးတွဲဓာတ်ပုံ',
  keepFeedback: 'ရက် 180',
  keepErrorsName: 'အက်ပ် ချို့ယွင်းချက်များ',
  keepErrors: 'နောက်ဆုံး ဖြစ်ပြီးနောက် ရက် 90',
  keepSuspendedName: 'ဆိုင်းငံ့ခံရသော အကောင့်များ - မှတ်တမ်းနှင့် အီးမေးလ်လိပ်စာ၏ ပြန်ဖတ်၍မရသော ကုဒ်',
  keepSuspended: 'နှစ်နှစ်',
  keepLogName: 'အကောင့်လုပ်ဆောင်ချက် လုံခြုံရေးမှတ်တမ်း (အကောင့်နံပါတ်သာ ပါပြီး အမည် မပါ)',
  keepLog: 'ခုနစ်နှစ်',
  keepBackupsName: 'အရန်မိတ္တူများ',
  keepBackups: 'အများဆုံး ရက် 14',
  rightsTitle: 'သင့်အခွင့်အရေးများ',
  rightsApp: 'အက်ပ်တွင် သင့်အချက်အလက်များကို ပြင်နိုင်၊ ဒေါင်းလုဒ်လုပ်နိုင်ပြီး အကောင့်ကို ဖျက်နိုင်သည်။',
  rightsDelete: 'အကောင့်ဖျက်နည်း',
  rightsWrite:
    'ဥပမာ - သဘောတူညီချက်ကို ရုပ်သိမ်းရန် ကျွန်ုပ်တို့ထံ စာရေးနိုင်ပါသည်။ မကျေနပ်ပါက Personal Data Protection Commission (ကိုယ်ရေးအချက်အလက် ကာကွယ်ရေး ကော်မရှင်) ကို ဆက်သွယ်နိုင်သည် -',
  ageTitle: 'အသက်',
  age: 'တို့အိမ်သည် အသက် 18 နှစ်နှင့် အထက် လူများအတွက် ဖြစ်သည်။',
  changesTitle: 'ပြောင်းလဲမှုများ',
  changes: 'ပြောင်းလဲမှုများကို ဤစာမျက်နှာတွင် ဖော်ပြပြီး အရေးကြီးသည်များကို အက်ပ်တွင် အသိပေးပါမည်။',
};

export function privacyTexts(lang: Lang): PrivacyTexts {
  return lang === 'my' ? privacyMy : privacyEn;
}
