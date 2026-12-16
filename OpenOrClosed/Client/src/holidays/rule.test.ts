import { describe, expect, it } from 'vitest';
import contract from './rule-contract.json';
import { buildRule, parseRule, type RuleModel } from './rule.js';

describe('rule contract', () => {
    it.each(contract.map((entry) => [entry.rule, entry]))('builds and parses %s', (_, entry) => {
        const model = entry.model as RuleModel;

        expect(buildRule(model)).toBe(entry.rule);
        expect(parseRule(entry.rule)).toEqual(model);
    });
});

describe('buildRule', () => {
    it.each<[string, RuleModel]>([
        ['month 13', { kind: 'date', month: 13, day: 1 }],
        ['30 February', { kind: 'date', month: 2, day: 30 }],
        ['day 0', { kind: 'date', month: 1, day: 0 }],
        ['a 5th weekday of one month', { kind: 'weekday', nth: 5, weekday: 'friday', month: 5 }],
        ['Easter + 100', { kind: 'easter', offset: 100 }],
        ['Easter - 100', { kind: 'easter', offset: -100 }],
        ['a fractional offset', { kind: 'easter', offset: 1.5 }],
        ['0 weeks', { kind: 'everyWeeks', weeks: 0, since: '2027-01-07' }],
        ['53 weeks', { kind: 'everyWeeks', weeks: 53, since: '2027-01-07' }],
        ['an invalid since', { kind: 'everyWeeks', weeks: 2, since: '2027-02-30' }],
        ['no weekday', { kind: 'weekday', nth: 1, weekday: '' as never, month: 6 }],
    ])('gives null for %s', (_, model) => {
        expect(buildRule(model)).toBeNull();
    });

    it('allows 29 February', () => {
        expect(buildRule({ kind: 'date', month: 2, day: 29 })).toBe('02-29');
    });

    it('allows a 5th weekday of every month', () => {
        expect(buildRule({ kind: 'weekday', nth: 5, weekday: 'friday', month: 'every' })).toBe(
            '5th friday in every month',
        );
    });

    it('writes a week, singular', () => {
        expect(buildRule({ kind: 'everyWeeks', weeks: 1, since: '2027-01-07' })).toBe('every 1 week since 2027-01-07');
    });
});

describe('parseRule', () => {
    it.each(['easter -2 P4D', '12-25 and 12-26', '', '1st monday in june', 'monday before 06-02', 'nonsense', '13-01'])(
        'gives null for %j',
        (rule) => {
            expect(parseRule(rule)).toBeNull();
        },
    );

    it('accepts a leading + on the Easter offset', () => {
        expect(parseRule('easter +1')).toEqual({ kind: 'easter', offset: 1 });
    });

    it('accepts any case for the weekday', () => {
        expect(parseRule('1st Monday in June')).toEqual({ kind: 'weekday', nth: 1, weekday: 'monday', month: 6 });
    });

    it('accepts weeks or week', () => {
        expect(parseRule('every 1 week since 2027-01-07')).toEqual({ kind: 'everyWeeks', weeks: 1, since: '2027-01-07' });
        expect(parseRule('every 3 weeks since 2027-01-07')).toEqual({ kind: 'everyWeeks', weeks: 3, since: '2027-01-07' });
    });

    it('trims', () => {
        expect(parseRule('  12-25 ')).toEqual({ kind: 'date', month: 12, day: 25 });
    });
});
