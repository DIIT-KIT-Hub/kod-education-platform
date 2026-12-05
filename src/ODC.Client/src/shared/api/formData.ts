/**
 * A value a multipart field can carry: text, a number, a yes/no, a file, or a list of them (one field per item).
 */
type FormValue = string | number | boolean | Blob | null | undefined | readonly (string | number | Blob)[];

/**
 * Builds the multipart body of a request from its typed fields (the OpenAPI schema of the form: uploads are Blobs), for
 * openapi-fetch's `bodySerializer`: `api.POST(path, { body: { title, file }, bodySerializer: toFormData })`. A list adds
 * the field once per item, a file keeps its name, an empty value (null, undefined) is left out; the server binds the
 * names regardless of case.
 * @param fields The fields.
 * @returns The form data.
 */
export function toFormData<T extends { [K in keyof T]: FormValue }>(fields: T): FormData {
    const form = new FormData();
    for (const [name, value] of Object.entries<FormValue>(fields)) {
        for (const item of Array.isArray(value) ? value : [value]) {
            if (item === null || item === undefined) {
                continue;
            }

            if (item instanceof File) {
                form.append(name, item, item.name);
            } else if (item instanceof Blob) {
                form.append(name, item);
            } else {
                form.append(name, String(item));
            }
        }
    }

    return form;
}
