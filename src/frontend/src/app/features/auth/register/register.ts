import { Component, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { AuthService } from '../../../core/auth/service';
import { PasswordInput } from '../password-input';

@Component({
  selector: 'app-register',
  imports: [ReactiveFormsModule, RouterLink, PasswordInput],
  templateUrl: './register.html',
  styleUrl: '../auth.css',
})
export class Register {
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);

  public readonly isSubmitting = signal(false);
  public readonly serverError = signal<string | null>(null);

  public readonly registerForm = new FormGroup(
    {
      email: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.email],
      }),

      password: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.minLength(8)],
      }),

      confirmPassword: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required],
      }),
    },
    {
      validators: (group) => {
        const { password, confirmPassword } = group.value;
        return confirmPassword && password !== confirmPassword ? { passwordMismatch: true } : null;
      },
    },
  );

  public onSubmit(): void {
    if (this.isSubmitting()) return;

    if (this.registerForm.invalid) {
      this.registerForm.markAllAsTouched();
      return;
    }

    const values = this.registerForm.getRawValue();

    this.serverError.set(null);
    this.isSubmitting.set(true);

    const request = {
      email: values.email,
      password: values.password,
    };

    this.authService
      .register(request)
      .pipe(
        finalize(() => {
          this.isSubmitting.set(false);
        }),
      )
      .subscribe({
        next: () => {
          void this.router.navigateByUrl('/dashboard');
        },

        error: (error: HttpErrorResponse) => {
          if (error.status === 400) {
            this.serverError.set(`Registreren is mislukt. Controleer je gegevens en wachtwoord.`);
            return;
          }

          if (error.status === 0) {
            this.serverError.set('Kan geen verbinding maken. Probeer het opnieuw.');
            return;
          }

          this.serverError.set('Registreren is mislukt. Probeer het opnieuw.');
        },
      });
  }
}
