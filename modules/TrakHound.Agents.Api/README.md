# TrakHound.Agents.Api
Lists the actions AI agents propose (Proposals), and approves or rejects them.

An agent built with `TrakHound.Agents` doesn't run a Write or Destructive tool under its Write Policy: it saves a **Proposal** instead, with the request the tool would send. A person reviews it here. Approving sends that request **as the person who approves it, with their permissions**. Rejecting means it's never sent. The `TrakHound.Agents.App` package is the page for reviewing them.

## Package Information
| Property | Value |
|---|---|
| Id | `TrakHound.Agents.Api` |
| Category | `api` |
| Default Route | `agents` |

## Storage
Proposals are kept in the `trakhound.agent_proposal` Table, created on first use. It's the same Table an agent's Function saves them to with `TableAgentProposalStore`, so the Api and the agents must use the same Table Service. Each Instance's Proposals are kept apart by its Instance ID.

## Parameters
| Parameter | Default | Description |
|---|---|---|
| `requireSignIn` | `true` | Only a signed-in caller can approve or reject. Calls from Functions and Workers, such as an agent's, have no caller, so this also stops an agent from deciding its own Proposals. Turn it off only on a development Instance without security |
| `proposalsRouterId` | *(empty)* | The Service Router of the Table Service the Proposals are kept in. Empty for the Api's own |

## Endpoints
All routes are relative to the API's route (default `agents`).

| Method | Route | Description |
|---|---|---|
| GET | `proposals` | Lists the Proposals, newest first. Query: `status` (Pending, Approved, Rejected, Expired or Failed), `agentId` and `take` (up to 1,000, default 100) |
| GET | `proposals/{id}` | Gets a Proposal |
| POST | `proposals/{id}/approve` | Approves a Pending Proposal and sends its request as you. Returns the Proposal: Approved if the request succeeded, Failed if it didn't, with the response as its `result` |
| POST | `proposals/{id}/reject` | Rejects a Pending Proposal. Query: `note` (why, kept as its `result`) |

Approve and Reject return:

- **403** when there's no signed-in caller and `requireSignIn` is on.
- **404** when there's no Proposal with that ID.
- **409** with the Proposal when it was already decided or it expired. Only one approval ever sends the request, even when two people approve at the same time.

A Pending Proposal past its `expires` time is Expired: it can't be approved.

### Examples
**List the Pending Proposals**
```bash
curl "http://localhost:8472/agents/proposals?status=Pending" -H "X-API-Key: <key>"
```

**Approve one**
```bash
curl -X POST "http://localhost:8472/agents/proposals/<id>/approve" -H "X-API-Key: <key>"
```

**Reject one**
```bash
curl -X POST "http://localhost:8472/agents/proposals/<id>/reject?note=Not%20a%20duplicate" -H "X-API-Key: <key>"
```

## Security
- **The approver's permissions decide.** The request runs as the caller, so it's refused if the person approving isn't allowed to make it. Give the people who review Proposals permission to the Apis the agents propose changes to.
- **The Api's Zone** must allow the Apis that approved requests are sent to, and its Table Service.
- **Keep Approve and Reject away from AI clients.** They aren't MCP Tools (`list_proposals` and `get_proposal` are). Keep this Api's **MCP Tools** setting at **Marked**, or keep **Read-only Tools only** on. With **All** and Read-only Tools only off, add `POST *` to its **Excluded MCP Tools**, so an assistant connected to the MCP Server can't approve on someone's behalf.
- **Don't give an agent this Api as tools** (`AgentToolSet.FromApi`) with approve and reject in its filter.
