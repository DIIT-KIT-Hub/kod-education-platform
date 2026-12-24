/**
 * A value a multipart field can carry: text, a number, a yes/no, a file, or a list of them (one field per item).
 */
type FormValue = string | number | boolean | Blob | null | undefined | readonly (string | number | Blob)[] | readonly FormGroup[];

/**
 * An item of a list whose items have fields of their own.
 */
interface FormGroup {
    readonly [field: string]: FormValue;
}

/**
 * Whether an item of a list has fields of its own.
 * @param item The item.
 * @returns True for a plain object.
 */
function isGroup(item: string | number | boolean | Blob | FormGroup): item is FormGroup {
    return typeof item === "object" && !(item instanceof Blob);
}

/**
 * Builds the multipart body of a request from its typed fields (the OpenAPI schema of the form: uploads are Blobs), for
 * openapi-fetch's `bodySerializer`: `api.POST(path, { body: { title, file }, bodySerializer: toFormData })`. A list adds
 * the field once per item, or, of items with fields of their own, names each by its place
 * (`stages[0].participants[1].userId`); a file keeps its name, an empty value (null, undefined) is left out; the server
 * binds the names regardless of case.
 * @param fields The fields.
 * @returns The form data.
 */
export function toFormData<T extends { [K in keyof T]: FormValue }>(fields: T): FormData {
    const form = new FormData();
    appendFields(form, "", fields);
    return form;
}

/**
 * Adds fields to a form.
 * @param form The form.
 * @param prefix What stands before their names.
 * @param fields The fields.
 */
function appendFields(form: FormData, prefix: string, fields: { readonly [field: string]: FormValue }): void {
    for (const [field, value] of Object.entries<FormValue>(fields)) {
        const name = prefix + field;
        const items = (Array.isArray(value) ? value : [value]) as readonly (
            string | number | boolean | Blob | FormGroup | null | undefined
        )[];
        items.forEach((item, index) => {
            if (item === null || item === undefined) {
                return;
            }

            if (item instanceof File) {
                form.append(name, item, item.name);
            } else if (item instanceof Blob) {
                form.append(name, item);
            } else if (isGroup(item)) {
                appendFields(form, `${name}[${index}].`, item);
            } else {
                form.append(name, String(item));
            }
        });
    }
}
