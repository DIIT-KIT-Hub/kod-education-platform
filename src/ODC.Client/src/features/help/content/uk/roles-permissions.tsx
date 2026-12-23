import { Ref, Related, Ui } from "@/features/help/components/Manual";
import { PermissionReference } from "@/features/help/components/RoleReference";

/**
 * The manual page "roles-permissions" (Ukrainian).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Дозвіл відкриває розділ або дію. Ви маєте дозволи ролей усіх своїх посад, а ще адміністратор може додати або забрати окремі
                дозволи особисто для Вас. Стовпець <Ui>У Вас</Ui> показує, що з переліку Ви вже маєте.
            </p>
            <p>
                Якщо потрібного дозволу немає, попросіть адміністратора організації додати його. Чиї документи відкриває кожен дозвіл на
                перегляд, пояснює сторінка <Ref to="documents-visibility" />.
            </p>
            <PermissionReference />
            <Related topics={["roles-system", "intro-access", "documents-visibility"]} />
        </>
    );
}
