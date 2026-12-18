/** Mirrors the API phone rule: 7–15 digits, optional leading +, and spaces, parentheses, hyphens or dots. */
export const isValidPhone = (phone: string) => {
  const digits = phone.replace(/\D/g, '').length;
  return /^\+?[\d ().-]+$/.test(phone) && digits >= 7 && digits <= 15;
};

export const isValidEmail = (email: string) => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email);
