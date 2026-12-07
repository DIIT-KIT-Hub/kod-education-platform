/** The weights of the first nine digits of a taxpayer number (РНОКПП) in its check digit. */
const weights = [-1, 5, 7, 9, 4, 6, 10, 5, 7];

/**
 * Tells whether ten digits end with the check digit of a taxpayer number (РНОКПП): the first nine digits weighted by
 * −1, 5, 7, 9, 4, 6, 10, 5, 7, the sum modulo 11, then modulo 10. The server checks the same.
 * @param value Ten digits.
 * @returns Whether the last digit is the check digit.
 */
export function hasTaxNumberCheckDigit(value: string): boolean {
    if (!/^\d{10}$/.test(value)) {
        return false;
    }

    let sum = 0;
    weights.forEach((weight, index) => {
        sum += weight * Number(value[index]);
    });
    return (((sum % 11) + 11) % 11) % 10 === Number(value[9]);
}
