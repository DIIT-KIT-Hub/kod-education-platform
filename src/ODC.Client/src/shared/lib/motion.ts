/**
 * How a script scrolls: smoothly, or at once for a person who asked their system for less motion. The styles follow that
 * wish by themselves (global.module.css), but a `behavior` given to a scrolling call wins over them.
 * @returns The behaviour for `scrollIntoView` and `scrollTo`.
 */
export function scrollBehavior(): ScrollBehavior {
    return window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth";
}
