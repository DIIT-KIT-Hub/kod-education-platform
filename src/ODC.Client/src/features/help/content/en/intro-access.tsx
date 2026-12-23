import { Ref, Related, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "intro-access" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Every action in the cabinet needs its own permission. A set of permissions is called a role, and an administrator assigns it
                together with a position.
            </p>
            <h2>Where permissions come from</h2>
            <p>Your permissions depend on:</p>
            <ul>
                <li>
                    <strong>Your position.</strong> For example, a lead engineer in the development department may have the “Employee” role.
                    If you hold several positions, the permissions of their roles add up.
                </li>
                <li>
                    <strong>Individual permissions.</strong> An administrator can grant or deny a single action to you alone.
                </li>
                <li>
                    <strong>The organization.</strong> A position counts in its own organization, so your permissions{" "}
                    <Ref to="intro-organizations">in another one</Ref> may differ.
                </li>
            </ul>
            <h2>How to see your permissions</h2>
            <p>
                Open <Ui>Profile</Ui> and expand <Ui>My permissions</Ui>. The same page shows your positions and roles. In this manual,
                pages about actions you have no permission for are marked “Permission required” with its name.
            </p>
            <h2>Which documents you see</h2>
            <p>
                Access to the documents section doesn't open every document of the organization. You see your own documents and those sent
                to you for signing. The rest depends on your permissions. More on this: <Ref to="documents-visibility" />.
            </p>
            <h2>If a section is missing</h2>
            <p>
                The menu doesn't show sections you have no access to. If you open one from a link, you see “You don't have access to this
                section”.
            </p>
            <p>
                To get access, write to the administrator of your organization or <Ref to="requests-new">create a request</Ref>. Describe
                what you need to do.
            </p>
            <p>
                A change takes effect within 5 minutes, and you don't need to sign in again. To see a new section in the menu, reload the
                page in the browser.
            </p>
            <Related topics={["roles-permissions", "roles-system", "profile-overview"]} />
        </>
    );
}
