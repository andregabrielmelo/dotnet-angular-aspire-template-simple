import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideLayoutGrid } from '@ng-icons/lucide';
import { ThemeToggle } from '../theme-toggle/theme-toggle';

/** The account pages (app.routes.ts): the logo and the theme toggle, then the page, centered. */
@Component({
  selector: 'app-auth-layout',
  imports: [RouterOutlet, RouterLink, NgIcon, ThemeToggle],
  providers: [provideIcons({ lucideLayoutGrid })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './auth-layout.html',
})
export class AuthLayout {}
