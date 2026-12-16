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
 * The package's English dictionary, registered as the backoffice does (keys flattened to
 * `openOrClosed_<key>`), so components render real text and a test can assert what an editor reads.
 */
import { umbLocalizationManager } from '@umbraco-cms/backoffice/localization-api';
import en from '../localization/en.js';

umbLocalizationManager.registerLocalization({
    $code: 'en',
    $dir: 'ltr',
    ...Object.fromEntries(Object.entries(en.openOrClosed).map(([key, value]) => [`openOrClosed_${key}`, value])),
} as never);
