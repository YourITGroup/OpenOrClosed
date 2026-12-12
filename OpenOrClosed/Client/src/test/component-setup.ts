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
