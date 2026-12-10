/** ASP.NET Identity default password policy, mirrored for live feedback (the server remains authoritative). */
export const PASSWORD_RULES: Array<{ id: string; label: string; test: (value: string) => boolean }> = [
  { id: 'length', label: '6 caracteres o más', test: (value) => value.length >= 6 },
  { id: 'upper', label: 'Una mayúscula', test: (value) => /\p{Lu}/u.test(value) },
  { id: 'lower', label: 'Una minúscula', test: (value) => /\p{Ll}/u.test(value) },
  { id: 'digit', label: 'Un número', test: (value) => /\d/.test(value) },
  { id: 'symbol', label: 'Un símbolo (! # $ …)', test: (value) => /[^\p{L}\d]/u.test(value) },
];

export const meetsPasswordPolicy = (value: string) => PASSWORD_RULES.every((rule) => rule.test(value));
