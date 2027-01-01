import { apiRequest } from "@/lib/apiClient";

export interface DocumentSummary {
  id: string;
  title: string;
  updatedAt: string;
}

export interface SharedDocumentSummary extends DocumentSummary {
  ownerName: string;
  effectiveRole: "Viewer" | "Editor";
}

export interface DocumentDetail extends DocumentSummary {
  ownerId: string;
  ownerName: string;
  effectiveRole: "Owner" | "Editor" | "Viewer";
  visibility: "Private" | "Public";
  publicRole: "None" | "Viewer" | "Editor";
  createdAt: string;
}

const baseUrl = "/api/documents";

export const documentsApi = {
  getOwned: () => apiRequest<DocumentSummary[]>(`${baseUrl}/owned`),

  getShared: () => apiRequest<SharedDocumentSummary[]>(`${baseUrl}/shared`),

  getById: (id: string) =>
    apiRequest<DocumentDetail>(`${baseUrl}/${encodeURIComponent(id)}`),

  create: (title?: string) =>
    apiRequest<DocumentDetail>(baseUrl, {
      method: "POST",
      body: JSON.stringify({ title }),
    }),

  rename: (id: string, title: string) =>
    apiRequest<DocumentDetail>(`${baseUrl}/${encodeURIComponent(id)}`, {
      method: "PATCH",
      body: JSON.stringify({ title }),
    }),

  delete: (id: string) =>
    apiRequest<void>(`${baseUrl}/${encodeURIComponent(id)}`, {
      method: "DELETE",
    }),
};
