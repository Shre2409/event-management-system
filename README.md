# XYZ Events - Event Management System

Full-stack Event Management System written in C# / .NET: ASP.NET Core Web API, Entity Framework Core + SQLite, JWT authentication and a Blazor (C#) user interface.

## Features
- JWT login with 3 roles: Super Admin, Event Organiser, Participant
- Events: create, edit, publish, delete (organisers manage their own events, admin manages all)
- Bookings: register, cancel, history; duplicate booking blocked; atomic seat/capacity control
- Reports: total events, confirmed/cancelled bookings, per-event capacity vs booked
- CI/CD with GitHub Actions, deployed to Azure App Service

## Run locally
    dotnet run
Open the URL printed in the console.

## Demo accounts
| Role | Email | Password |
|---|---|---|
| Super Admin | admin@x.com | admin123 |
| Organiser | org@x.com | org123 |
| Participant | register on the login page | - |

## API
| Method | Endpoint | Role |
|---|---|---|
| POST | /api/register, /api/login | public |
| GET | /api/events | public |
| POST/PUT/DELETE | /api/events, /api/events/{id} | organiser, admin |
| PATCH | /api/events/{id}/publish | organiser, admin |
| POST | /api/events/{id}/book | participant |
| POST | /api/bookings/{id}/cancel | participant |
| GET | /api/bookings/me | any logged-in user |
| GET | /api/report | organiser, admin |
| GET/PATCH | /api/users, /api/users/{id}/role | admin |

## Live demo
https://YOUR-APP-NAME.azurewebsites.net
