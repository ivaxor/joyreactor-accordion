import { Component, signal, ChangeDetectionStrategy } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { Footer } from './footer/footer';
import { NavbarRoot } from './navbar/navbar-root/navbar-root';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, Footer, NavbarRoot],
  templateUrl: './app.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './app.scss'
})
export class App {
  protected readonly title = signal('JR Accordion');
}