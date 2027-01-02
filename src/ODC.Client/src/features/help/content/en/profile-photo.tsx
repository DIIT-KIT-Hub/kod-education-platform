import { Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "profile-photo" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The cabinet doesn't open without a photo: after you sign in, you see the “Add a profile photo” page. The photo helps
                colleagues recognize you in documents, chats, news and the structure.
            </p>
            <Steps>
                <li>
                    Click <Ui>Choose or drop a photo</Ui> and pick a JPEG, PNG, WebP, AVIF or GIF file up to 15 MB.
                </li>
                <li>
                    Drag the photo in the round frame until your face is in the middle, or press the place that should become the middle. On
                    a keyboard, use the arrow keys.
                </li>
                <li>
                    Zoom in or out with the <Ui>Zoom</Ui> slider.
                </li>
                <li>
                    Click <Ui>Save photo</Ui>. The message “Photo saved” appears.
                </li>
            </Steps>
            <h2>How to change the photo</h2>
            <p>
                In your profile, on the <Ui>Profile</Ui> tab, click your photo and repeat these steps. The new photo replaces the previous
                one everywhere.
            </p>
            <h2>Who sees the photo</h2>
            <p>
                Only people who are signed in to the cabinet see it. The cabinet removes the place where it was taken and other hidden data
                of the file.
            </p>
            <Related topics={["profile-overview", "account-activation"]} />
        </>
    );
}
