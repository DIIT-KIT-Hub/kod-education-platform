/** The weights of the first seven digits of a code of the state register (ЄДРПОУ). */
const weights = [1, 2, 3, 4, 5, 6, 7];

/** The weights of the codes from 30000000 to 60000000. */
const middleWeights = [7, 1, 2, 3, 4, 5, 6];

/**
 * The weighted sum of the first seven digits modulo 11.
 * @param value Eight digits.
 * @param chosen The weights.
 * @param added What is added to every weight.
 * @returns The remainder, 0 to 10.
 */
function remainderOf(value: string, chosen: readonly number[], added: number): number {
    return chosen.reduce((sum, weight, index) => sum + (weight + added) * Number(value[index]), 0) % 11;
}

/**
 * Tells whether eight digits end with the check digit of a code of the state register (ЄДРПОУ). The server checks the same.
 * @param value The digits.
 * @returns Whether it is a code.
 */
export function isEdrpou(value: string): boolean {
    if (!/^\d{8}$/.test(value)) {
        return false;
    }

    const number = Number(value);
    const chosen = number >= 30_000_000 && number <= 60_000_000 ? middleWeights : weights;
    const first = remainderOf(value, chosen, 0);
    return (first < 10 ? first : remainderOf(value, chosen, 2) % 10) === Number(value[7]);
}
