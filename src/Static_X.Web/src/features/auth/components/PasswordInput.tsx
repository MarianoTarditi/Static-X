import { useId, useState, type InputHTMLAttributes } from 'react';
import { Icon } from '@/components/ui';
import { PASSWORD_RULES } from '../password';
import styles from './Password.module.css';

export interface PasswordInputProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'type'> {
  label: string;
  error?: string;
  /** Shows the policy checklist under the field. */
  showRules?: boolean;
  /** Shows "Las contraseñas coinciden" when true. */
  matches?: boolean;
  fieldClassName?: string;
}

/** Password field with a show/hide toggle and optional live policy checklist. */
export function PasswordInput({ label, error, showRules, matches, fieldClassName, id, value, ...rest }: PasswordInputProps) {
  const generated = useId();
  const inputId = id ?? generated;
  const [visible, setVisible] = useState(false);
  const text = typeof value === 'string' ? value : '';
  const described = [showRules ? `${inputId}-rules` : null, error ? `${inputId}-error` : null].filter(Boolean).join(' ') || undefined;
  return (
    <div className={fieldClassName}>
      <label className="sx-label" htmlFor={inputId}>{label}</label>
      <div className={styles.pw}>
        <input id={inputId} className={error ? 'sx-input is-error' : 'sx-input'} type={visible ? 'text' : 'password'} value={value}
          aria-invalid={error ? true : undefined} aria-describedby={described} {...rest} />
        <button className={styles.eye} type="button" aria-label={visible ? 'Ocultar contraseña' : 'Mostrar contraseña'}
          aria-pressed={visible} onClick={() => setVisible((current) => !current)} disabled={rest.disabled}>
          <Icon name={visible ? 'eyeOff' : 'eye'} />
        </button>
      </div>
      {showRules ? (
        <ul className={styles.rules} id={`${inputId}-rules`} aria-label="Requisitos de la contraseña">
          {PASSWORD_RULES.map((rule) => {
            const ok = rule.test(text);
            return (
              <li key={rule.id} className={ok ? styles.ok : undefined}>
                {ok ? <Icon name="check" /> : <span className={styles.dot} aria-hidden="true" />}
                {rule.label}<span className="visually-hidden">{ok ? ', cumplido' : ', pendiente'}</span>
              </li>
            );
          })}
        </ul>
      ) : null}
      {matches ? <p className={styles.match}><Icon name="check" />Las contraseñas coinciden</p> : null}
      {error ? <p className="sx-error-text" id={`${inputId}-error`}>{error}</p> : null}
    </div>
  );
}
