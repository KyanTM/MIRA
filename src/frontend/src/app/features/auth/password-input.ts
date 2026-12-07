import { Component, input, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faEye, faEyeSlash } from '@fortawesome/free-solid-svg-icons';

@Component({
  selector: 'app-password-input',
  imports: [ReactiveFormsModule, FontAwesomeModule],
  template: `
    <input
      class="field-control"
      [id]="fieldId()"
      [formControl]="control()"
      required
      [type]="visible() ? 'text' : 'password'"
      [autocomplete]="autocomplete()"
      [attr.aria-describedby]="describedBy()"
      [attr.aria-invalid]="invalid()"
    />
    <button
      type="button"
      [attr.aria-label]="label()"
      [attr.aria-pressed]="visible()"
      (click)="visible.set(!visible())"
    >
      <fa-icon [icon]="visible() ? hideIcon : showIcon" aria-hidden="true" />
    </button>
  `,
  styles: `
    :host {
      position: relative;
      display: block;
    }
    input {
      min-height: 46px;
      padding-right: 3rem;
    }
    button {
      position: absolute;
      inset: 1px 1px 1px auto;
      width: 44px;
      cursor: pointer;
      color: var(--mira-text-muted);
    }
    button:hover {
      color: var(--mira-blue-800);
    }
  `,
})
export class PasswordInput {
  readonly fieldId = input.required<string>();
  readonly control = input.required<FormControl<string>>();
  readonly autocomplete = input.required<'current-password' | 'new-password'>();
  readonly label = input('Wachtwoord tonen');
  readonly describedBy = input<string | null>(null);
  readonly invalid = input(false);
  readonly visible = signal(false);
  readonly showIcon = faEye;
  readonly hideIcon = faEyeSlash;
}
