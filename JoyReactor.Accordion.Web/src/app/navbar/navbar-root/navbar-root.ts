import { Component, ChangeDetectionStrategy } from '@angular/core';
import { NavbarHealthCheck } from '../navbar-healthcheck/navbar-healthcheck';
import { RouterModule } from '@angular/router';

@Component({
  selector: 'app-navbar-root',
  imports: [RouterModule, NavbarHealthCheck],
  templateUrl: './navbar-root.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './navbar-root.scss',
})
export class NavbarRoot { }