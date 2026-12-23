import { Related, Ui } from "@/features/help/components/Manual";
import { AdministratorRoleName, SystemRoleReference } from "@/features/help/components/RoleReference";

/**
 * The manual page "roles-system" (Ukrainian).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Роль призначають разом із посадою. Якщо у Вас кілька посад, дозволи їхніх ролей додаються. У таблиці — початковий набір,
                спільний для всіх організацій кабінету.
            </p>
            <SystemRoleReference />
            <p>
                Назви й дозволи ролей могли змінити, а також додати власні ролі. Чинний перелік бачать люди з доступом до розділу{" "}
                <Ui>Адміністрування</Ui> → <Ui>Ролі та дозволи</Ui>.
            </p>
            <p>
                Роль «
                <AdministratorRoleName />» завжди має всі дозволи, і забрати їх у неї не можна.
            </p>
            <Related topics={["roles-permissions", "admin-roles", "intro-access"]} />
        </>
    );
}
