import { Injectable } from '@angular/core';

@Injectable({
  providedIn: 'root',
})
export class SearchAnimationEmojiService {
  private year = 2000;

  private animationEmojisByDate: { from: Date; to: Date; emojis: string[] }[] = [
    { from: new Date(this.year, 0, 1), to: new Date(this.year, 0, 1), emojis: ['🎁', '🎄', '🥂'] }, // New Year
    { from: new Date(this.year, 1, 14), to: new Date(this.year, 1, 14), emojis: ['💘', '💝', '💌', '💔'] }, // Valentine's Day
    { from: new Date(this.year, 2, 8), to: new Date(this.year, 2, 8), emojis: ['🌷', '🪻', '🌹', '🌼', '🌺', '💐'] }, // International Women's Day
    { from: new Date(this.year, 3, 1), to: new Date(this.year, 3, 1), emojis: ['🤡'] }, // April Fools
    { from: new Date(this.year, 5, 28), to: new Date(this.year, 5, 28), emojis: ['🏳️‍🌈', '🌈'] }, // International LGBT Pride Day
    { from: new Date(this.year, 7, 8), to: new Date(this.year, 7, 8), emojis: ['🐈', '🐈‍⬛'] }, // International Cat Day
    { from: new Date(this.year, 8, 21), to: new Date(this.year, 8, 21), emojis: ['🕊️', '☮️'] }, // International Day of Peace
    { from: new Date(this.year, 9, 31), to: new Date(this.year, 9, 31), emojis: ['🎃', '👻'] }, // Halloween
    { from: new Date(this.year, 11, 25), to: new Date(this.year, 11, 25), emojis: ['🎅🏻', '🎄', '🍪', '🥛'] }, // Christmas
    { from: new Date(this.year, 11, 31), to: new Date(this.year, 11, 31), emojis: ['🎁', '🎄', '🥂'] }, // New Year

    // International Beer Day
    { from: new Date(2026, 7, 7), to: new Date(2026, 7, 7), emojis: ['🍺', '🍻'] },
    { from: new Date(2027, 7, 6), to: new Date(2027, 7, 6), emojis: ['🍺', '🍻'] },
    { from: new Date(2028, 7, 4), to: new Date(2028, 7, 4), emojis: ['🍺', '🍻'] },

    // Programmer's Day    
    { from: new Date(2026, 8, 13), to: new Date(2026, 8, 13), emojis: ['🤖', '💻'] },
    { from: new Date(2027, 8, 13), to: new Date(2027, 8, 13), emojis: ['🤖', '💻'] },
    { from: new Date(2028, 8, 12), to: new Date(2028, 8, 12), emojis: ['🤖', '💻'] },

    // Thanksgiving
    { from: new Date(2026, 10, 26), to: new Date(2026, 10, 26), emojis: ['🦃'] },
    { from: new Date(2027, 10, 25), to: new Date(2027, 10, 25), emojis: ['🦃'] },
    { from: new Date(2028, 10, 23), to: new Date(2028, 10, 23), emojis: ['🦃'] },

    // Hanukkah
    { from: new Date(2026, 11, 4), to: new Date(2026, 11, 12), emojis: ['✡️', '🕎'] },
    { from: new Date(2027, 11, 24), to: new Date(2028, 0, 1), emojis: ['✡️', '🕎'] },
    { from: new Date(2028, 11, 12), to: new Date(2028, 11, 20), emojis: ['✡️', '🕎'] },
  ];

  getEmojis(date = new Date()): string[] {
    const currentDay = new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime();

    const emojis = this.animationEmojisByDate
      .filter(({ from, to }) => {
        const fromYear = from.getFullYear() === this.year ? date.getFullYear() : from.getFullYear();
        const toYear = to.getFullYear() === this.year ? date.getFullYear() : to.getFullYear();

        const startDay = new Date(fromYear, from.getMonth(), from.getDate()).getTime();
        const endDay = new Date(toYear, to.getMonth(), to.getDate()).getTime();
        return currentDay >= startDay && currentDay <= endDay;
      })
      .flatMap(e => e.emojis);

    if (emojis.length === 0)
      return ['🪗'];

    for (let i = emojis.length - 1; i > 0; i--) {
      const randomIndex = Math.floor(Math.random() * (i + 1));
      [emojis[i], emojis[randomIndex]] = [emojis[randomIndex], emojis[i]];
    }

    return emojis;
  }
}
