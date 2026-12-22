import { useId, type InputHTMLAttributes } from 'react'

interface FormFieldProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'id' | 'aria-invalid' | 'aria-describedby'> {
  label: string
  error?: string | undefined
  /** Text that is always left-to-right (addresses, emails), whatever the page direction. */
  ltr?: boolean
}

/** Label, input and error tied together, so screen readers announce the error with the field. */
export function FormField({ label, error, ltr = false, className, ...input }: FormFieldProps) {
  const id = useId()
  const errorId = `${id}-error`
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      <input
        {...input}
        id={id}
        dir={ltr ? 'ltr' : undefined}
        className={['input', ltr ? 'input-ltr' : '', className ?? ''].join(' ').trim()}
        aria-invalid={error ? true : undefined}
        aria-describedby={error ? errorId : undefined}
      />
      {error ? (
        <p id={errorId} className="field-error">
          {error}
        </p>
      ) : null}
    </div>
  )
}
