/** `YYYY-MM-DD` from a stored date, ignoring any time or timezone that came with it. */
function dateKey(date: string | null | undefined): string {
    return /^(\d{4})-(\d{2})-(\d{2})/.exec(date ?? '')?.[0] ?? '';
}

/**
 * Special days in ascending date order. Entries without a date yet stay at the bottom, in the
 * order they were added, and equal dates keep their relative order (the sort is stable).
 */
export function sortByDate<T extends { date: string | null }>(days: T[]): T[] {
    const dated = days.filter((day) => dateKey(day.date) !== '');
    const undated = days.filter((day) => dateKey(day.date) === '');

    dated.sort((a, b) => dateKey(a.date).localeCompare(dateKey(b.date)));

    return [...dated, ...undated];
}
