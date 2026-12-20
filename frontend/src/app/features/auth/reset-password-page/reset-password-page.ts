import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { AccountService } from '../account-service';
import { takeFragmentParams } from '../../../core/router/fragment-params';

type Status = 'idle' | 'saving' | 'done' | 'invalid-link';

/**
 * Opened from the reset email, `/auth/reset-password#email=…&code=…`: sets a new password with the
 * email and code in the link's fragment, which never reaches a server's logs. They're read once,
 * when the page opens, and the fragment is cleared. Every session of the account ends, so the user
 * signs in again with the new password.
 */
@Component({
  selector: 'app-reset-password-page',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './reset-password-page.html',
})
export class ResetPasswordPage {
  private readonly account = inject(AccountService);
  private readonly formBuilder = inject(FormBuilder);

  private readonly link = takeFragmentParams();
  private readonly email = this.link.get('email');
  private readonly code = this.link.get('code');

  readonly status = signal<Status>('idle');
  readonly passwordError = signal<string | null>(null);
  readonly errorMessage = signal<string | null>(null);

  readonly form = this.formBuilder.nonNullable.group({
    newPassword: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(128)]],
  });

  submit(): void {
    const { email, code } = this;
    if (!email || !code) {
      this.status.set('invalid-link');
      return;
    }
    if (this.form.invalid || this.status() === 'saving') {
      this.form.markAllAsTouched();
      return;
    }

    this.status.set('saving');
    this.passwordError.set(null);
    this.errorMessage.set(null);
    this.account.resetPassword(email, code, this.form.getRawValue().newPassword).subscribe({
      next: () => this.status.set('done'),
      error: (error: HttpErrorResponse) => {
        const errors = (error.status === 400 ? (error.error?.errors ?? {}) : {}) as Record<
          string,
          string[]
        >;
        // A wrong, expired or malformed code is a 400 with no field errors (request validation
        // answers every password rule first, with field errors), as are field errors on the link's
        // code or email.
        const noFieldErrors = error.status === 400 && Object.keys(errors).length === 0;
        if (noFieldErrors || errors['code'] || errors['email']) {
          this.status.set('invalid-link');
          return;
        }
        this.status.set('idle');
        if (errors['newPassword']) {
          this.passwordError.set(errors['newPassword'][0]);
        } else {
          this.errorMessage.set('Your password could not be changed. Please try again later.');
        }
      },
    });
  }
}
