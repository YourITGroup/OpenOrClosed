// Lit prints a dev-mode banner once per test file; it says nothing about the code under test.
((globalThis as { litIssuedWarnings?: Set<string> }).litIssuedWarnings ??= new Set()).add('dev-mode');

/**
 * happy-dom has no ElementInternals, and every UUI form control (`uui-input`, `uui-toggle`,
 * `uui-button`, ...) calls `attachInternals()` in its constructor. This stub lets them construct
 * and render.
 *
 * It reports every control as valid, so native constraint validation and Umbraco's validation
 * context (`umbBindToValidation`) are not exercised by component tests. Assert on what the editor
 * renders itself (`.day-error`), and leave real form validity to an end-to-end test.
 */
if (!('attachInternals' in HTMLElement.prototype)) {
    Object.defineProperty(HTMLElement.prototype, 'attachInternals', {
        configurable: true,
        value(): Partial<ElementInternals> {
            return {
                form: null,
                labels: [] as unknown as NodeList,
                states: new Set() as unknown as CustomStateSet,
                validationMessage: '',
                willValidate: true,
                validity: { valid: true } as ValidityState,
                setFormValue() {},
                setValidity() {},
                checkValidity: () => true,
                reportValidity: () => true,
            };
        },
    });
}

/**
 * happy-dom has no SVGAElement, and the backoffice router's window click handler tests
 * `instanceof SVGAElement` on every click - so clicking any uui-button would reject. Nothing here is
 * ever an SVG link, so an empty class answers that test truthfully.
 */
if (!('SVGAElement' in globalThis)) {
    (globalThis as Record<string, unknown>).SVGAElement = class SVGAElement {};
}

/**
 * English, registered as the backoffice does (sections flattened to `<section>_<key>`): Umbraco's
 * own, for the built-in keys the editors use (general_name, buttons_save, ...), then the package's.
 * Components render real text, so a test asserts what an editor reads.
 */
import { umbLocalizationManager } from '@umbraco-cms/backoffice/localization-api';
// Not in the package's exports map, so reached by path; test-only.
import core from '../../node_modules/@umbraco-cms/backoffice/dist-cms/assets/lang/en.js';
import en from '../localization/en.js';

const flatten = (dictionary: Record<string, Record<string, unknown>>) =>
    Object.fromEntries(
        Object.entries(dictionary).flatMap(([section, entries]) =>
            Object.entries(entries).map(([key, value]) => [`${section}_${key}`, value]),
        ),
    );

umbLocalizationManager.registerLocalization({
    $code: 'en',
    $dir: 'ltr',
    ...flatten(core as Record<string, Record<string, unknown>>),
    ...flatten(en as Record<string, Record<string, unknown>>),
} as never);
