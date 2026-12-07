# TrakHound.Agents.App

A page for reviewing the actions AI agents propose (Proposals). It lists the Pending Proposals and shows each one: what the agent wants to do, why, the request it would send and when it expires. Approve it to send the request as you, with your permissions, or reject it with an optional note. **History** lists the decided ones with their responses.

It calls the `TrakHound.Agents.Api` package, which keeps the Proposals. The package depends on it (any 0.x version), so installing this App also installs the Api.

## Package Information
| Property | Value |
|---|---|
| Id | `TrakHound.Agents.App` |
| Category | `app` |
| Default Name | `Agent Proposals` |
| Default Route | `agents/proposals` |

## Parameters
| Parameter | Default | Description |
|---|---|---|
| `agentsApiRoute` | `agents` | The route of the `TrakHound.Agents.Api` configuration to use |

## Who can approve
The App's calls to the Api run as the signed-in user, so approving sends the Proposal's request with that user's permissions: a user who isn't allowed to make the request gets its error as the Proposal's response, and the Proposal is Failed. Users need permission to read the Api's endpoints to see the Proposals, and to its `approve` and `reject` endpoints to decide them. The Api refuses decisions from users who aren't signed in (its `requireSignIn` parameter).

## Styles
`wwwroot/th` has copies of the App styles from `styles/` in this repository (`th-app.css` and the `standard` theme), which a test checks. The App's own styles are in `wwwroot/app.css`.

## Debugging
`Program.cs` runs the App outside an Instance. Its calls to the Agents Api go to the Instance in `trakhound.debug.json` (`instanceUrl`, default `http://localhost:8472`), which needs `TrakHound.Agents.Api` installed. They're sent with the `apiKey` there, so approving and rejecting run as that API Key.
