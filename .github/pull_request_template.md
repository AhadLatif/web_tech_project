## Summary
- What changed and why?
- Related GitHub issue: #

## Ownership & Scope Check
- [ ] Changes stay inside my assigned feature folder (or hotspot changes were coordinated in chat)
- [ ] No secrets, `.env` files, or credentials committed
- [ ] Updated `docs/api-contract.md` if any route/DTO/SignalR contract changed
- [ ] Updated my feature doc (`docs/features/*.md`) and AI decision log (`docs/ai-decision-logs/*.md`) if applicable

## Verification Performed
- [ ] Frontend: `npm run typecheck && npm run lint && npm run test && npm run build`
- [ ] Backend: `dotnet format apps/api/Api.csproj --verify-no-changes && dotnet build && dotnet test`
- [ ] Manually tested in browser

