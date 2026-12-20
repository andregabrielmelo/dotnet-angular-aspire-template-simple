import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { ResetPasswordPage } from './reset-password-page';
import { AccountService } from '../account-service';

describe('ResetPasswordPage', () => {
  afterEach(() => {
    history.replaceState(null, '', '/');
  });

  function setup(
    resetPassword: ReturnType<typeof vi.fn>,
    fragment = 'email=ada%40example.com&code=abc',
  ) {
    history.replaceState(null, '', `/auth/reset-password#${fragment}`);
    TestBed.configureTestingModule({
      imports: [ResetPasswordPage],
      providers: [provideRouter([]), { provide: AccountService, useValue: { resetPassword } }],
    });
    const fixture = TestBed.createComponent(ResetPasswordPage);
    fixture.detectChanges();
    const page = fixture.componentInstance;
    const text = () => (fixture.nativeElement as HTMLElement).textContent ?? '';
    const submit = (newPassword: string) => {
      page.form.setValue({ newPassword });
      page.submit();
      fixture.detectChanges();
    };
    return { submit, text, resetPassword };
  }

  const badRequest = (errors: Record<string, string[]>) =>
    throwError(() => new HttpErrorResponse({ status: 400, error: { errors } }));

  it('sets the new password with the email and code in the link fragment', () => {
    const { submit, text, resetPassword } = setup(vi.fn().mockReturnValue(of(undefined)));

    submit('a new passphrase');

    expect(resetPassword).toHaveBeenCalledWith('ada@example.com', 'abc', 'a new passphrase');
    expect(text()).toContain("you're signed out everywhere");
  });

  it('clears the fragment once it has read the link', () => {
    setup(vi.fn());

    expect(window.location.hash).toBe('');
  });

  it('treats a link without a code as invalid, without calling the API', () => {
    const { submit, text, resetPassword } = setup(vi.fn(), 'email=ada%40example.com');

    submit('a new passphrase');

    expect(resetPassword).not.toHaveBeenCalled();
    expect(text()).toContain('Send a new link');
  });

  it('offers a new link when the code is wrong or expired', () => {
    const { submit, text } = setup(
      vi.fn().mockReturnValue(badRequest({ code: ['The link is invalid or has expired.'] })),
    );

    submit('a new passphrase');

    expect(text()).toContain('Send a new link');
  });

  it('offers a new link for a 400 without field errors', () => {
    const { submit, text } = setup(
      vi.fn().mockReturnValue(
        throwError(
          () =>
            new HttpErrorResponse({
              status: 400,
              error: { detail: 'The link is invalid or has expired. Ask for a new one.' },
            }),
        ),
      ),
    );

    submit('a new passphrase');

    expect(text()).toContain('Send a new link');
  });

  it('shows a rejected password next to its field', () => {
    const { submit, text } = setup(
      vi.fn().mockReturnValue(badRequest({ newPassword: ['Passwords must be at least 8.'] })),
    );

    submit('a new passphrase');

    expect(text()).toContain('Passwords must be at least 8.');
  });

  it('does not send a short password', () => {
    const { submit, resetPassword } = setup(vi.fn());

    submit('short');

    expect(resetPassword).not.toHaveBeenCalled();
  });
});
