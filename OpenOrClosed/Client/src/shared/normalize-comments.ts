/**
 * Values saved by OpenOrClosed 3.x (Umbraco 13) leave out empty comment keys altogether, e.g.
 * `{"dayoftheweek":"Sunday","day":0,"isOpen":false,"hoursOfBusiness":[]}`. A textarea bound to a
 * missing key renders the text "undefined", and typing into it saves that text back. Fill the
 * gaps once at load time so the rest of the editor can assume the keys exist.
 */
interface MaybeCommented {
    openComment?: string | null;
    closedComment?: string | null;
    hoursOfBusiness?: Array<{ comment?: string | null }> | null;
}

export function normalizeComments<T extends MaybeCommented>(days: T[]): T[] {
    return days.map((day) => ({
        ...day,
        openComment: day.openComment ?? '',
        closedComment: day.closedComment ?? '',
        hoursOfBusiness: (day.hoursOfBusiness ?? []).map((hours) => ({
            ...hours,
            comment: hours.comment ?? '',
        })),
    })) as T[];
}
