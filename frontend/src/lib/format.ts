const moneyFormat = new Intl.NumberFormat("en-GB", { style: "currency", currency: "TRY", currencyDisplay: "narrowSymbol" });
const qtyFormat = new Intl.NumberFormat("en-GB", { maximumFractionDigits: 4 });
const dateFormat = new Intl.DateTimeFormat("en-GB", { day: "2-digit", month: "2-digit", year: "numeric" });
const dateTimeFormat = new Intl.DateTimeFormat("en-GB", { dateStyle: "short", timeStyle: "short" });

export const money = (value: number) => moneyFormat.format(value);
export const qty = (value: number) => qtyFormat.format(value);
export const date = (iso: string) => dateFormat.format(new Date(iso.length === 10 ? `${iso}T12:00:00` : iso));
export const dateTime = (iso: string) => dateTimeFormat.format(new Date(iso));

export const round2 = (value: number) => Math.round((value + Number.EPSILON) * 100) / 100;
export const round4 = (value: number) => Math.round((value + Number.EPSILON) * 10000) / 10000;
