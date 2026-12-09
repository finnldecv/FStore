import { useState } from 'react';
import { Form } from 'react-bootstrap';

interface PasswordInputProps {
  value: string;
  onChange: (value: string) => void;
  autoComplete?: string;
}

/** Password field with a show/hide toggle. The toggle label avoids the word "password" so the field label stays unique. */
export const PasswordInput = ({ value, onChange, autoComplete }: PasswordInputProps) => {
  const [visible, setVisible] = useState(false);
  return (
    <div className="password-field">
      <Form.Control
        type={visible ? 'text' : 'password'}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        autoComplete={autoComplete}
        required
      />
      <button
        type="button"
        className="toggle"
        aria-label={visible ? 'Hide characters' : 'Show characters'}
        aria-pressed={visible}
        onClick={() => setVisible((v) => !v)}
      >
        <i className={`fa-regular ${visible ? 'fa-eye-slash' : 'fa-eye'}`} aria-hidden="true"></i>
      </button>
    </div>
  );
};
