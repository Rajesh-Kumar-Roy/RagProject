import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';

// Same shapes as the C# records in Models/RagModels.cs
export interface SearchHit {
  text: string;
  source: string;
  score: number;
}

export interface ChatAnswer {
  answer: string;
  sources: SearchHit[];
}

export interface UploadResult {
  file: string;
  chunks: number;
}

@Injectable({ providedIn: 'root' })
export class RagApi {
  private http = inject(HttpClient);
  private baseUrl = 'http://localhost:5000/api';

  /** POST /api/documents — upload a file as multipart/form-data */
  upload(file: File) {
    const form = new FormData();
    form.append('file', file);   // name "file" must match the C# parameter IFormFile file
    return this.http.post<UploadResult>(`${this.baseUrl}/documents`, form);
  }

  /** POST /api/chat — ask a question */
  ask(question: string) {
    return this.http.post<ChatAnswer>(`${this.baseUrl}/chat`, { question });
  }
}