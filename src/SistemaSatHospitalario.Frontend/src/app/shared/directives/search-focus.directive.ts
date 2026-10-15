import { Directive, ElementRef, HostListener, inject } from '@angular/core';

@Directive({
  selector: '[appSearchFocus]',
  standalone: true
})
export class SearchFocusDirective {
  private readonly el = inject(ElementRef<HTMLInputElement>);

  @HostListener('window:keydown', ['$event'])
  onKeyDown(event: KeyboardEvent) {
    const isAltK = event.altKey && event.key.toLowerCase() === 'k';
    const isCtrlShiftK = (event.ctrlKey || event.metaKey) && event.shiftKey && event.key.toLowerCase() === 'k';
    const isCtrlK = (event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k';

    if (isAltK || isCtrlShiftK || isCtrlK) {
      const target = event.target as HTMLElement;
      if (target && (target.tagName === 'TEXTAREA' || (target.tagName === 'INPUT' && target !== this.el.nativeElement))) {
        return;
      }
      event.preventDefault();
      event.stopPropagation();
      this.el.nativeElement.focus();
      this.el.nativeElement.select();
    }
  }
}
