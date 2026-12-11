import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RagApi, SearchHit } from './rag-api';

interface Message {
  role: 'user' | 'assistant';
  text: string;
  sources?: SearchHit[];
}

@Component({
  selector: 'app-root',
  imports: [FormsModule],
  templateUrl: './app.html',
  styleUrl: './app.css'
})
export class App {
  private api = inject(RagApi);

  // signals = reactive state; the page updates automatically when they change
  question = signal('');
  messages = signal<Message[]>([]);
  loading = signal(false);
  uploading = signal(false);
  uploadStatus = signal('');

  onFileSelected(event: Event) {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;

    this.uploading.set(true);
    this.uploadStatus.set(`Uploading ${file.name}...`);

    this.api.upload(file).subscribe({
      next: result => {
        this.uploadStatus.set(`✅ ${result.file} indexed into ${result.chunks} chunk(s)`);
        this.uploading.set(false);
        input.value = '';   // allow selecting the same file again
      },
      error: err => {
        this.uploadStatus.set(`❌ Upload failed: ${err.error?.error ?? err.message}`);
        this.uploading.set(false);
      }
    });
  }

  send() {
    const q = this.question().trim();
    if (!q || this.loading()) return;

    // show the user's message immediately
    this.messages.update(list => [...list, { role: 'user', text: q }]);
    this.question.set('');
    this.loading.set(true);

    this.api.ask(q).subscribe({
      next: result => {
        this.messages.update(list => [
          ...list,
          { role: 'assistant', text: result.answer, sources: result.sources }
        ]);
        this.loading.set(false);
      },
      error: err => {
        this.messages.update(list => [
          ...list,
          { role: 'assistant', text: `Error: ${err.message}` }
        ]);
        this.loading.set(false);
      }
    });
  }
}