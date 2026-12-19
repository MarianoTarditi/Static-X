/**
 * ASP.NET Identity default password policy, mirrored exactly for live feedback (the server remains authoritative).
 * Identity counts only ASCII letters and digits as alphanumeric, so accented letters such as «ñ» count as symbols.
 */
export const PASSWORD_RULES: Array<{ id: string; label: string; test: (value: string) => boolean }> = [
  { id: 'length', label: '6 caracteres o más', test: (value) => value.length >= 6 },
  { id: 'upper', label: 'Una mayúscula', test: (value) => /[A-Z]/.test(value) },
  { id: 'lower', label: 'Una minúscula', test: (value) => /[a-z]/.test(value) },
  { id: 'digit', label: 'Un número', test: (value) => /[0-9]/.test(value) },
  { id: 'symbol', label: 'Un símbolo (! # $ …)', test: (value) => /[^A-Za-z0-9]/.test(value) },
];

export const meetsPasswordPolicy = (value: string) => PASSWORD_RULES.every((rule) => rule.test(value));
